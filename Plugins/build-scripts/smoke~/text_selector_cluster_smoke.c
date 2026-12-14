#include "lottie_text_native.h"

#include <stdio.h>
#include <stdlib.h>

#define TAG(a, b, c, d) \
    (((uint32_t)(a) << 24) | ((uint32_t)(b) << 16) | \
     ((uint32_t)(c) << 8) | (uint32_t)(d))

typedef struct shape_case {
    const char *name;
    const char *font_path;
    const uint16_t *text;
    uint32_t text_length;
    uint32_t direction;
    uint32_t script_tag;
    const char *language;
    const uint32_t *expected_clusters;
    uint32_t expected_count;
} shape_case;

static int read_file(const char *path, uint8_t **bytes, uint32_t *length)
{
    FILE *file;
    long size;
    size_t read_count;
    *bytes = NULL;
    *length = 0u;
    file = fopen(path, "rb");
    if (file == NULL || fseek(file, 0, SEEK_END) != 0) {
        if (file != NULL) fclose(file);
        fprintf(stderr, "Could not open font %s\n", path);
        return 0;
    }
    size = ftell(file);
    if (size <= 0 || (unsigned long)size > UINT32_MAX ||
        fseek(file, 0, SEEK_SET) != 0) {
        fclose(file);
        fprintf(stderr, "Invalid font size for %s\n", path);
        return 0;
    }
    *bytes = (uint8_t *)malloc((size_t)size);
    if (*bytes == NULL) {
        fclose(file);
        fprintf(stderr, "Could not allocate %ld bytes for %s\n", size, path);
        return 0;
    }
    read_count = fread(*bytes, 1u, (size_t)size, file);
    fclose(file);
    if (read_count != (size_t)size) {
        free(*bytes);
        *bytes = NULL;
        fprintf(stderr, "Could not read complete font %s\n", path);
        return 0;
    }
    *length = (uint32_t)size;
    return 1;
}

static int run_case(const shape_case *test)
{
    uint8_t *font_bytes;
    uint32_t font_length;
    bc_text_font *font = NULL;
    bc_text_glyph *glyphs = NULL;
    uint32_t glyph_count = 0u;
    uint32_t index;
    bc_text_result result;
    int passed = 0;

    if (!read_file(test->font_path, &font_bytes, &font_length)) return 0;
    result = bc_text_font_create(font_bytes, font_length, 0, &font);
    free(font_bytes);
    if (result != BC_TEXT_SUCCESS) {
        fprintf(stderr, "%s font creation failed with result %d\n",
            test->name, (int)result);
        return 0;
    }
    result = bc_text_font_shape(font, test->text, test->text_length,
        0u, test->text_length, 72u, test->direction, test->script_tag,
        test->language, NULL, 0u, &glyph_count);
    if (result != BC_TEXT_INSUFFICIENT_BUFFER || glyph_count == 0u) {
        fprintf(stderr, "%s shape sizing failed with result %d and count %u\n",
            test->name, (int)result, glyph_count);
        goto cleanup;
    }
    glyphs = (bc_text_glyph *)calloc(glyph_count, sizeof(*glyphs));
    if (glyphs == NULL) {
        fprintf(stderr, "%s glyph allocation failed\n", test->name);
        goto cleanup;
    }
    result = bc_text_font_shape(font, test->text, test->text_length,
        0u, test->text_length, 72u, test->direction, test->script_tag,
        test->language, glyphs, glyph_count, &glyph_count);
    if (result != BC_TEXT_SUCCESS) {
        fprintf(stderr, "%s shaping failed with result %d\n",
            test->name, (int)result);
        goto cleanup;
    }

    printf("%s clusters:", test->name);
    for (index = 0u; index < glyph_count; index++)
        printf(" %u", glyphs[index].cluster);
    putchar('\n');
    if (glyph_count != test->expected_count) {
        fprintf(stderr, "%s expected %u glyph clusters but found %u\n",
            test->name, test->expected_count, glyph_count);
        goto cleanup;
    }
    for (index = 0u; index < glyph_count; index++) {
        if (glyphs[index].cluster != test->expected_clusters[index]) {
            fprintf(stderr,
                "%s cluster %u expected %u but found %u; re-audit selector semantics\n",
                test->name, index, test->expected_clusters[index],
                glyphs[index].cluster);
            goto cleanup;
        }
    }
    passed = 1;

cleanup:
    free(glyphs);
    bc_text_font_destroy(font);
    return passed;
}

int main(int argc, char **argv)
{
    static const uint16_t office[] = {
        0x006f, 0x0066, 0x0066, 0x0069, 0x0063, 0x0065
    };
    static const uint16_t arabic[] = {
        0x0627, 0x0644, 0x0633, 0x0644, 0x0627, 0x0645,
        0x0020, 0x0639, 0x0644, 0x064a, 0x0643, 0x0645
    };
    static const uint16_t devanagari[] = {
        0x0928, 0x092e, 0x0938, 0x094d, 0x0924, 0x0947, 0x0020,
        0x0926, 0x0941, 0x0928, 0x093f, 0x092f, 0x093e
    };
    static const uint32_t office_clusters[] = {0u, 1u, 4u, 5u};
    static const uint32_t arabic_clusters[] = {
        11u, 10u, 9u, 9u, 8u, 7u, 6u, 5u, 4u, 3u, 2u, 1u, 0u
    };
    static const uint32_t devanagari_clusters[] = {
        0u, 1u, 2u, 4u, 4u, 6u, 7u, 9u, 9u, 11u, 11u
    };
    shape_case cases[3];
    uint32_t index;

    if (argc != 4) {
        fprintf(stderr, "usage: %s LATIN_FONT ARABIC_FONT DEVANAGARI_FONT\n", argv[0]);
        return 64;
    }
    cases[0] = (shape_case){"Latin office", argv[1], office, 6u, 4u,
        TAG('L', 'a', 't', 'n'), "en", office_clusters, 4u};
    cases[1] = (shape_case){"Arabic", argv[2], arabic, 12u, 5u,
        TAG('A', 'r', 'a', 'b'), "ar", arabic_clusters, 13u};
    cases[2] = (shape_case){"Devanagari", argv[3], devanagari, 13u, 4u,
        TAG('D', 'e', 'v', 'a'), "hi", devanagari_clusters, 11u};
    for (index = 0u; index < 3u; index++) {
        if (!run_case(&cases[index])) return 1;
    }
    puts("Text selector cluster smoke passed: ligature, bidi, and Indic mappings are non-bijective.");
    return 0;
}
