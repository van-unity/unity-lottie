project(
  'babycheese-lottie-text',
  'c',
  version: '1.0.0',
  default_options: ['c_std=c11', 'warning_level=3']
)

text_dependencies = [
  dependency('freetype2'),
  dependency('harfbuzz'),
  dependency('harfbuzz-subset'),
  dependency('sheenbidi')
]

library(
  'babycheese-lottie-text',
  ['lottie_text_native.c', 'lottie_text_subset.c'],
  dependencies: text_dependencies,
  gnu_symbol_visibility: 'hidden',
  install: true,
  version: meson.project_version()
)
