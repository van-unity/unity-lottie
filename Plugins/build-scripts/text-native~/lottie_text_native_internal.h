#ifndef BABYCHEESE_LOTTIE_TEXT_NATIVE_INTERNAL_H
#define BABYCHEESE_LOTTIE_TEXT_NATIVE_INTERNAL_H

#include "lottie_text_native.h"

#include <hb.h>
#include <hb-ft.h>
#include <ft2build.h>
#include FT_FREETYPE_H

struct bc_text_font {
    uint8_t *bytes;
    size_t byte_count;
    FT_Library library;
    FT_Face face;
    hb_font_t *harfbuzz_font;
    uint32_t pixel_size;
    uint32_t face_index;
};

#endif
