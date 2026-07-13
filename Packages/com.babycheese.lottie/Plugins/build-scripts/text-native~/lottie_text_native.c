#include "lottie_text_native_internal.h"

#include <SheenBidi/SheenBidi.h>
#include <limits.h>
#include <stdlib.h>
#include <string.h>

typedef struct outline_sink {
    bc_text_outline_command *commands;
    uint32_t capacity;
    uint32_t count;
} outline_sink;

static int is_unicode_scalar(uint32_t codepoint)
{
    return codepoint <= 0x10FFFFu && !(codepoint >= 0xD800u && codepoint <= 0xDFFFu);
}

static SBLevel base_level(uint32_t base_direction)
{
    if (base_direction == 1u)
        return 0;
    if (base_direction == 2u)
        return 1;
    return SBLevelDefaultLTR;
}

static bc_text_result validate_text(const uint16_t *text, uint32_t text_length)
{
    if (text_length != 0u && text == NULL)
        return BC_TEXT_INVALID_ARGUMENT;
    if (text_length > INT_MAX)
        return BC_TEXT_UNSUPPORTED;
    return BC_TEXT_SUCCESS;
}

static void emit_outline(outline_sink *sink, uint8_t verb,
    float x1, float y1, float x2, float y2, float x3, float y3)
{
    if (sink->count < sink->capacity && sink->commands != NULL) {
        bc_text_outline_command *command = &sink->commands[sink->count];
        memset(command, 0, sizeof(*command));
        command->verb = verb;
        command->x1 = x1;
        command->y1 = y1;
        command->x2 = x2;
        command->y2 = y2;
        command->x3 = x3;
        command->y3 = y3;
    }
    if (sink->count != UINT32_MAX)
        sink->count++;
}

static void outline_move(hb_draw_funcs_t *functions, void *draw_data,
    hb_draw_state_t *state, float x, float y, void *user_data)
{
    (void)functions;
    (void)state;
    (void)user_data;
    emit_outline((outline_sink *)draw_data, 0u, x, y, 0.0f, 0.0f, 0.0f, 0.0f);
}

static void outline_line(hb_draw_funcs_t *functions, void *draw_data,
    hb_draw_state_t *state, float x, float y, void *user_data)
{
    (void)functions;
    (void)state;
    (void)user_data;
    emit_outline((outline_sink *)draw_data, 1u, x, y, 0.0f, 0.0f, 0.0f, 0.0f);
}

static void outline_quadratic(hb_draw_funcs_t *functions, void *draw_data,
    hb_draw_state_t *state, float control_x, float control_y,
    float x, float y, void *user_data)
{
    (void)functions;
    (void)state;
    (void)user_data;
    emit_outline((outline_sink *)draw_data, 2u,
        control_x, control_y, x, y, 0.0f, 0.0f);
}

static void outline_cubic(hb_draw_funcs_t *functions, void *draw_data,
    hb_draw_state_t *state, float control1_x, float control1_y,
    float control2_x, float control2_y, float x, float y, void *user_data)
{
    (void)functions;
    (void)state;
    (void)user_data;
    emit_outline((outline_sink *)draw_data, 3u,
        control1_x, control1_y, control2_x, control2_y, x, y);
}

static void outline_close(hb_draw_funcs_t *functions, void *draw_data,
    hb_draw_state_t *state, void *user_data)
{
    (void)functions;
    (void)state;
    (void)user_data;
    emit_outline((outline_sink *)draw_data, 4u,
        0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f);
}

static bc_text_result bc_text_font_set_pixel_size(bc_text_font *font, uint32_t pixel_size)
{
    if (font == NULL || pixel_size == 0u || pixel_size > 16384u)
        return BC_TEXT_INVALID_ARGUMENT;
    if (font->pixel_size == pixel_size)
        return BC_TEXT_SUCCESS;
    if (FT_Set_Pixel_Sizes(font->face, 0u, pixel_size) != 0)
        return BC_TEXT_NATIVE_FAILURE;
    hb_ft_font_changed(font->harfbuzz_font);
    font->pixel_size = pixel_size;
    return BC_TEXT_SUCCESS;
}

bc_text_result bc_text_font_create(const uint8_t *font_data, uint32_t font_length,
    int32_t face_index, bc_text_font **font)
{
    bc_text_font *created;
    if (font == NULL || font_data == NULL || font_length == 0u ||
        font_length > (uint32_t)LONG_MAX || face_index < 0)
        return BC_TEXT_INVALID_ARGUMENT;
    *font = NULL;
    created = (bc_text_font *)calloc(1u, sizeof(*created));
    if (created == NULL)
        return BC_TEXT_ALLOCATION_FAILED;
    created->bytes = (uint8_t *)malloc(font_length);
    if (created->bytes == NULL) {
        free(created);
        return BC_TEXT_ALLOCATION_FAILED;
    }
    memcpy(created->bytes, font_data, font_length);
    created->byte_count = font_length;
    if (FT_Init_FreeType(&created->library) != 0 ||
        FT_New_Memory_Face(created->library, created->bytes,
            (FT_Long)font_length, (FT_Long)face_index, &created->face) != 0 ||
        FT_Set_Pixel_Sizes(created->face, 0u, 64u) != 0) {
        bc_text_font_destroy(created);
        return BC_TEXT_NATIVE_FAILURE;
    }
    created->pixel_size = 64u;
    created->face_index = (uint32_t)face_index;
    created->harfbuzz_font = hb_ft_font_create_referenced(created->face);
    if (created->harfbuzz_font == NULL) {
        bc_text_font_destroy(created);
        return BC_TEXT_ALLOCATION_FAILED;
    }
    *font = created;
    return BC_TEXT_SUCCESS;
}

void bc_text_font_destroy(bc_text_font *font)
{
    if (font == NULL)
        return;
    if (font->harfbuzz_font != NULL)
        hb_font_destroy(font->harfbuzz_font);
    if (font->face != NULL)
        FT_Done_Face(font->face);
    if (font->library != NULL)
        FT_Done_FreeType(font->library);
    free(font->bytes);
    memset(font, 0, sizeof(*font));
    free(font);
}

bc_text_result bc_text_font_has_glyph(bc_text_font *font,
    uint32_t codepoint, uint8_t *has_glyph)
{
    if (font == NULL || has_glyph == NULL || !is_unicode_scalar(codepoint))
        return BC_TEXT_INVALID_ARGUMENT;
    *has_glyph = FT_Get_Char_Index(font->face, (FT_ULong)codepoint) != 0u ? 1u : 0u;
    return BC_TEXT_SUCCESS;
}

bc_text_result bc_text_font_shape(bc_text_font *font, const uint16_t *text,
    uint32_t text_length, uint32_t item_offset, uint32_t item_length,
    uint32_t pixel_size, uint32_t direction, uint32_t script_tag,
    const char *language, bc_text_glyph *glyphs, uint32_t glyph_capacity,
    uint32_t *glyph_count)
{
    hb_buffer_t *buffer;
    hb_glyph_info_t *infos;
    hb_glyph_position_t *positions;
    unsigned int count;
    unsigned int index;
    bc_text_result status;
    if (font == NULL || glyph_count == NULL ||
        (direction != HB_DIRECTION_LTR && direction != HB_DIRECTION_RTL) ||
        item_offset > text_length || item_length > text_length - item_offset)
        return BC_TEXT_INVALID_ARGUMENT;
    status = validate_text(text, text_length);
    if (status != BC_TEXT_SUCCESS)
        return status;
    status = bc_text_font_set_pixel_size(font, pixel_size);
    if (status != BC_TEXT_SUCCESS)
        return status;
    buffer = hb_buffer_create();
    if (buffer == NULL)
        return BC_TEXT_ALLOCATION_FAILED;
    hb_buffer_set_cluster_level(buffer, HB_BUFFER_CLUSTER_LEVEL_MONOTONE_GRAPHEMES);
    hb_buffer_add_utf16(buffer, text, (int)text_length,
        item_offset, (int)item_length);
    hb_buffer_set_direction(buffer, (hb_direction_t)direction);
    if (script_tag != 0u)
        hb_buffer_set_script(buffer, hb_script_from_iso15924_tag(script_tag));
    if (language != NULL && language[0] != '\0')
        hb_buffer_set_language(buffer, hb_language_from_string(language, -1));
    hb_buffer_guess_segment_properties(buffer);
    if (!hb_buffer_allocation_successful(buffer)) {
        hb_buffer_destroy(buffer);
        return BC_TEXT_ALLOCATION_FAILED;
    }
    hb_shape(font->harfbuzz_font, buffer, NULL, 0u);
    infos = hb_buffer_get_glyph_infos(buffer, &count);
    positions = hb_buffer_get_glyph_positions(buffer, &count);
    *glyph_count = count;
    if (count != 0u && (glyphs == NULL || glyph_capacity < count)) {
        hb_buffer_destroy(buffer);
        return BC_TEXT_INSUFFICIENT_BUFFER;
    }
    for (index = 0u; index < count; index++) {
        glyphs[index].glyph_id = infos[index].codepoint;
        glyphs[index].cluster = infos[index].cluster;
        glyphs[index].x_advance = positions[index].x_advance;
        glyphs[index].y_advance = positions[index].y_advance;
        glyphs[index].x_offset = positions[index].x_offset;
        glyphs[index].y_offset = positions[index].y_offset;
        glyphs[index].flags = (uint32_t)hb_glyph_info_get_glyph_flags(&infos[index]);
    }
    hb_buffer_destroy(buffer);
    return BC_TEXT_SUCCESS;
}

bc_text_result bc_text_font_get_outline(bc_text_font *font, uint32_t glyph_id,
    uint32_t pixel_size, bc_text_outline_command *commands,
    uint32_t command_capacity, uint32_t *command_count)
{
    hb_draw_funcs_t *functions;
    outline_sink sink;
    bc_text_result status;
    if (font == NULL || command_count == NULL)
        return BC_TEXT_INVALID_ARGUMENT;
    status = bc_text_font_set_pixel_size(font, pixel_size);
    if (status != BC_TEXT_SUCCESS)
        return status;
    functions = hb_draw_funcs_create();
    if (functions == NULL)
        return BC_TEXT_ALLOCATION_FAILED;
    hb_draw_funcs_set_move_to_func(functions, outline_move, NULL, NULL);
    hb_draw_funcs_set_line_to_func(functions, outline_line, NULL, NULL);
    hb_draw_funcs_set_quadratic_to_func(functions, outline_quadratic, NULL, NULL);
    hb_draw_funcs_set_cubic_to_func(functions, outline_cubic, NULL, NULL);
    hb_draw_funcs_set_close_path_func(functions, outline_close, NULL, NULL);
    sink.commands = commands;
    sink.capacity = command_capacity;
    sink.count = 0u;
    if (!hb_font_draw_glyph_or_fail(font->harfbuzz_font, glyph_id, functions, &sink)) {
        hb_draw_funcs_destroy(functions);
        return BC_TEXT_MISSING_GLYPH;
    }
    hb_draw_funcs_destroy(functions);
    *command_count = sink.count;
    return sink.count > command_capacity || (sink.count != 0u && commands == NULL)
        ? BC_TEXT_INSUFFICIENT_BUFFER
        : BC_TEXT_SUCCESS;
}

static bc_text_result enumerate_bidi(const uint16_t *text, uint32_t text_length,
    uint32_t base_direction, bc_text_bidi_run *runs, uint32_t run_capacity,
    uint32_t *run_count, bc_text_mirror *mirrors, uint32_t mirror_capacity,
    uint32_t *mirror_count)
{
    SBCodepointSequence sequence;
    SBAlgorithmRef algorithm;
    SBUInteger paragraph_offset;
    uint32_t found_runs = 0u;
    uint32_t found_mirrors = 0u;
    bc_text_result status = validate_text(text, text_length);
    if (status != BC_TEXT_SUCCESS)
        return status;
    if (base_direction > 2u || run_count == NULL || mirror_count == NULL)
        return BC_TEXT_INVALID_ARGUMENT;
    if (text_length == 0u) {
        *run_count = 0u;
        *mirror_count = 0u;
        return BC_TEXT_SUCCESS;
    }
    sequence.stringEncoding = SBStringEncodingUTF16;
    sequence.stringBuffer = text;
    sequence.stringLength = text_length;
    algorithm = SBAlgorithmCreate(&sequence);
    if (algorithm == NULL)
        return BC_TEXT_ALLOCATION_FAILED;
    paragraph_offset = 0u;
    while (paragraph_offset < sequence.stringLength) {
        SBUInteger paragraph_length = 0u;
        SBUInteger separator_length = 0u;
        SBParagraphRef paragraph;
        SBLineRef line;
        const SBRun *source_runs;
        SBUInteger source_run_count;
        SBUInteger index;
        SBMirrorLocatorRef locator;
        SBAlgorithmGetParagraphBoundary(algorithm, paragraph_offset,
            sequence.stringLength - paragraph_offset,
            &paragraph_length, &separator_length);
        (void)separator_length;
        if (paragraph_length == 0u)
            break;
        paragraph = SBAlgorithmCreateParagraph(algorithm, paragraph_offset,
            paragraph_length, base_level(base_direction));
        if (paragraph == NULL) {
            SBAlgorithmRelease(algorithm);
            return BC_TEXT_NATIVE_FAILURE;
        }
        line = SBParagraphCreateLine(paragraph, paragraph_offset, paragraph_length);
        if (line == NULL) {
            SBParagraphRelease(paragraph);
            SBAlgorithmRelease(algorithm);
            return BC_TEXT_NATIVE_FAILURE;
        }
        source_run_count = SBLineGetRunCount(line);
        source_runs = SBLineGetRunsPtr(line);
        for (index = 0u; index < source_run_count; index++) {
            if (source_runs[index].offset > UINT32_MAX ||
                source_runs[index].length > UINT32_MAX || found_runs == UINT32_MAX) {
                SBLineRelease(line);
                SBParagraphRelease(paragraph);
                SBAlgorithmRelease(algorithm);
                return BC_TEXT_UNSUPPORTED;
            }
            if (found_runs < run_capacity && runs != NULL) {
                runs[found_runs].offset = (uint32_t)source_runs[index].offset;
                runs[found_runs].length = (uint32_t)source_runs[index].length;
                runs[found_runs].level = source_runs[index].level;
                memset(runs[found_runs].reserved, 0, sizeof(runs[found_runs].reserved));
            }
            found_runs++;
        }
        locator = SBMirrorLocatorCreate();
        if (locator == NULL) {
            SBLineRelease(line);
            SBParagraphRelease(paragraph);
            SBAlgorithmRelease(algorithm);
            return BC_TEXT_ALLOCATION_FAILED;
        }
        SBMirrorLocatorLoadLine(locator, line, text);
        while (SBMirrorLocatorMoveNext(locator)) {
            const SBMirrorAgent *agent = SBMirrorLocatorGetAgent(locator);
            if (agent->index > UINT32_MAX || found_mirrors == UINT32_MAX) {
                SBMirrorLocatorRelease(locator);
                SBLineRelease(line);
                SBParagraphRelease(paragraph);
                SBAlgorithmRelease(algorithm);
                return BC_TEXT_UNSUPPORTED;
            }
            if (found_mirrors < mirror_capacity && mirrors != NULL) {
                mirrors[found_mirrors].index = (uint32_t)agent->index;
                mirrors[found_mirrors].codepoint = agent->codepoint;
                mirrors[found_mirrors].mirror = agent->mirror;
            }
            found_mirrors++;
        }
        SBMirrorLocatorRelease(locator);
        SBLineRelease(line);
        SBParagraphRelease(paragraph);
        paragraph_offset += paragraph_length;
    }
    SBAlgorithmRelease(algorithm);
    *run_count = found_runs;
    *mirror_count = found_mirrors;
    if ((run_capacity != UINT32_MAX &&
         (found_runs > run_capacity || (found_runs != 0u && runs == NULL))) ||
        (mirror_capacity != UINT32_MAX &&
         (found_mirrors > mirror_capacity || (found_mirrors != 0u && mirrors == NULL))))
        return BC_TEXT_INSUFFICIENT_BUFFER;
    return BC_TEXT_SUCCESS;
}

bc_text_result bc_text_bidi_runs(const uint16_t *text, uint32_t text_length,
    uint32_t base_direction, bc_text_bidi_run *runs, uint32_t run_capacity,
    uint32_t *run_count)
{
    uint32_t ignored_mirrors = 0u;
    return enumerate_bidi(text, text_length, base_direction,
        runs, run_capacity, run_count, NULL, UINT32_MAX, &ignored_mirrors);
}

bc_text_result bc_text_bidi_mirrors(const uint16_t *text, uint32_t text_length,
    uint32_t base_direction, bc_text_mirror *mirrors, uint32_t mirror_capacity,
    uint32_t *mirror_count)
{
    uint32_t ignored_runs = 0u;
    return enumerate_bidi(text, text_length, base_direction,
        NULL, UINT32_MAX, &ignored_runs,
        mirrors, mirror_capacity, mirror_count);
}

bc_text_result bc_text_script_runs(const uint16_t *text, uint32_t text_length,
    bc_text_script_run *runs, uint32_t run_capacity, uint32_t *run_count)
{
    SBCodepointSequence sequence;
    SBScriptLocatorRef locator;
    uint32_t count = 0u;
    bc_text_result status = validate_text(text, text_length);
    if (status != BC_TEXT_SUCCESS)
        return status;
    if (run_count == NULL)
        return BC_TEXT_INVALID_ARGUMENT;
    if (text_length == 0u) {
        *run_count = 0u;
        return BC_TEXT_SUCCESS;
    }
    sequence.stringEncoding = SBStringEncodingUTF16;
    sequence.stringBuffer = text;
    sequence.stringLength = text_length;
    locator = SBScriptLocatorCreate();
    if (locator == NULL)
        return BC_TEXT_ALLOCATION_FAILED;
    SBScriptLocatorLoadCodepoints(locator, &sequence);
    while (SBScriptLocatorMoveNext(locator)) {
        const SBScriptAgent *agent = SBScriptLocatorGetAgent(locator);
        if (agent->offset > UINT32_MAX || agent->length > UINT32_MAX || count == UINT32_MAX) {
            SBScriptLocatorRelease(locator);
            return BC_TEXT_UNSUPPORTED;
        }
        if (count < run_capacity && runs != NULL) {
            runs[count].offset = (uint32_t)agent->offset;
            runs[count].length = (uint32_t)agent->length;
            runs[count].script_tag = SBScriptGetUnicodeTag(agent->script);
        }
        count++;
    }
    SBScriptLocatorRelease(locator);
    *run_count = count;
    return count > run_capacity || (count != 0u && runs == NULL)
        ? BC_TEXT_INSUFFICIENT_BUFFER
        : BC_TEXT_SUCCESS;
}
