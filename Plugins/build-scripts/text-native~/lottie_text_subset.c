#include "lottie_text_native_internal.h"

#include <hb-subset.h>
#include <stdlib.h>
#include <string.h>

static int is_unicode_scalar(uint32_t codepoint)
{
    return codepoint <= 0x10FFFFu && !(codepoint >= 0xD800u && codepoint <= 0xDFFFu);
}

bc_text_result bc_text_font_subset(bc_text_font *font,
    const uint32_t *codepoints, uint32_t codepoint_count,
    uint8_t *subset_data, uint32_t subset_capacity, uint32_t *subset_length)
{
    hb_blob_t *blob;
    hb_face_t *face;
    hb_subset_input_t *input;
    hb_set_t *unicodes;
    hb_set_t *name_ids;
    hb_face_t *subset_face;
    hb_blob_t *subset_blob;
    const char *data;
    unsigned int length = 0u;
    uint32_t index;
    if (font == NULL || subset_length == NULL ||
        (codepoint_count != 0u && codepoints == NULL) ||
        font->byte_count > UINT32_MAX)
        return BC_TEXT_INVALID_ARGUMENT;
    blob = hb_blob_create((const char *)font->bytes, (unsigned int)font->byte_count,
        HB_MEMORY_MODE_READONLY, NULL, NULL);
    if (blob == NULL)
        return BC_TEXT_ALLOCATION_FAILED;
    face = hb_face_create_or_fail(blob, font->face_index);
    hb_blob_destroy(blob);
    if (face == NULL)
        return BC_TEXT_NATIVE_FAILURE;
    input = hb_subset_input_create_or_fail();
    if (input == NULL) {
        hb_face_destroy(face);
        return BC_TEXT_ALLOCATION_FAILED;
    }
    unicodes = hb_subset_input_unicode_set(input);
    name_ids = hb_subset_input_set(input, HB_SUBSET_SETS_NAME_ID);
    /* Preserve copyright plus OFL license text/URL records when the source has them. */
    hb_set_add(name_ids, 0u);
    hb_set_add(name_ids, 13u);
    hb_set_add(name_ids, 14u);
    hb_subset_input_set_flags(input,
        HB_SUBSET_FLAGS_NO_HINTING | HB_SUBSET_FLAGS_RETAIN_GIDS);
    for (index = 0u; index < codepoint_count; index++) {
        if (!is_unicode_scalar(codepoints[index])) {
            hb_subset_input_destroy(input);
            hb_face_destroy(face);
            return BC_TEXT_INVALID_ARGUMENT;
        }
        hb_set_add(unicodes, codepoints[index]);
    }
    subset_face = hb_subset_or_fail(face, input);
    hb_subset_input_destroy(input);
    hb_face_destroy(face);
    if (subset_face == NULL)
        return BC_TEXT_NATIVE_FAILURE;
    subset_blob = hb_face_reference_blob(subset_face);
    hb_face_destroy(subset_face);
    if (subset_blob == NULL)
        return BC_TEXT_NATIVE_FAILURE;
    data = hb_blob_get_data(subset_blob, &length);
    *subset_length = length;
    if (length > subset_capacity || (length != 0u && subset_data == NULL)) {
        hb_blob_destroy(subset_blob);
        return BC_TEXT_INSUFFICIENT_BUFFER;
    }
    if (length != 0u)
        memcpy(subset_data, data, length);
    hb_blob_destroy(subset_blob);
    return BC_TEXT_SUCCESS;
}
