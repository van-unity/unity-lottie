#ifndef BABYCHEESE_LOTTIE_TEXT_NATIVE_H
#define BABYCHEESE_LOTTIE_TEXT_NATIVE_H

#include <stddef.h>
#include <stdint.h>

#if defined(_WIN32)
#define BC_TEXT_EXPORT __declspec(dllexport)
#else
#define BC_TEXT_EXPORT __attribute__((visibility("default")))
#endif

#ifdef __cplusplus
extern "C" {
#endif

typedef struct bc_text_font bc_text_font;

typedef enum bc_text_result {
    BC_TEXT_SUCCESS = 0,
    BC_TEXT_INVALID_ARGUMENT = 1,
    BC_TEXT_ALLOCATION_FAILED = 2,
    BC_TEXT_NATIVE_FAILURE = 3,
    BC_TEXT_INSUFFICIENT_BUFFER = 4,
    BC_TEXT_MISSING_GLYPH = 5,
    BC_TEXT_UNSUPPORTED = 6
} bc_text_result;

typedef struct bc_text_glyph {
    uint32_t glyph_id;
    uint32_t cluster;
    int32_t x_advance;
    int32_t y_advance;
    int32_t x_offset;
    int32_t y_offset;
    uint32_t flags;
} bc_text_glyph;

typedef struct bc_text_outline_command {
    uint8_t verb;
    uint8_t reserved[3];
    float x1;
    float y1;
    float x2;
    float y2;
    float x3;
    float y3;
} bc_text_outline_command;

typedef struct bc_text_bidi_run {
    uint32_t offset;
    uint32_t length;
    uint8_t level;
    uint8_t reserved[3];
} bc_text_bidi_run;

typedef struct bc_text_script_run {
    uint32_t offset;
    uint32_t length;
    uint32_t script_tag;
} bc_text_script_run;

typedef struct bc_text_mirror {
    uint32_t index;
    uint32_t codepoint;
    uint32_t mirror;
} bc_text_mirror;

BC_TEXT_EXPORT bc_text_result bc_text_font_create(
    const uint8_t *font_data,
    uint32_t font_length,
    int32_t face_index,
    bc_text_font **font);

BC_TEXT_EXPORT void bc_text_font_destroy(bc_text_font *font);

BC_TEXT_EXPORT bc_text_result bc_text_font_has_glyph(
    bc_text_font *font,
    uint32_t codepoint,
    uint8_t *has_glyph);

BC_TEXT_EXPORT bc_text_result bc_text_font_shape(
    bc_text_font *font,
    const uint16_t *text,
    uint32_t text_length,
    uint32_t item_offset,
    uint32_t item_length,
    uint32_t pixel_size,
    uint32_t direction,
    uint32_t script_tag,
    const char *language,
    bc_text_glyph *glyphs,
    uint32_t glyph_capacity,
    uint32_t *glyph_count);

BC_TEXT_EXPORT bc_text_result bc_text_font_get_outline(
    bc_text_font *font,
    uint32_t glyph_id,
    uint32_t pixel_size,
    bc_text_outline_command *commands,
    uint32_t command_capacity,
    uint32_t *command_count);

BC_TEXT_EXPORT bc_text_result bc_text_font_subset(
    bc_text_font *font,
    const uint32_t *codepoints,
    uint32_t codepoint_count,
    uint8_t *subset_data,
    uint32_t subset_capacity,
    uint32_t *subset_length);

BC_TEXT_EXPORT bc_text_result bc_text_bidi_runs(
    const uint16_t *text,
    uint32_t text_length,
    uint32_t base_direction,
    bc_text_bidi_run *runs,
    uint32_t run_capacity,
    uint32_t *run_count);

BC_TEXT_EXPORT bc_text_result bc_text_script_runs(
    const uint16_t *text,
    uint32_t text_length,
    bc_text_script_run *runs,
    uint32_t run_capacity,
    uint32_t *run_count);

BC_TEXT_EXPORT bc_text_result bc_text_bidi_mirrors(
    const uint16_t *text,
    uint32_t text_length,
    uint32_t base_direction,
    bc_text_mirror *mirrors,
    uint32_t mirror_capacity,
    uint32_t *mirror_count);

#ifdef __cplusplus
}
#endif

#endif
