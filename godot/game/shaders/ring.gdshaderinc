// Rows of Render/RingTexture: four texels each, 256 rows per layer.
uniform sampler2DArray uRing : filter_nearest, repeat_disable;

vec4 ringRow(int row, int texel) { return texelFetch(uRing, ivec3(texel, row & 255, row >> 8), 0); }
