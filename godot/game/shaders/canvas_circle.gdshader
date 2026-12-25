shader_type canvas_item;
// Render/Canvas2D: clips to a circle. Centre and radius in pixels.
uniform vec3 uCircle;
varying vec2 vAt;

void vertex() {
	vAt = (MODEL_MATRIX * vec4(VERTEX, 0., 1.)).xy;
}

void fragment() {
	COLOR.a *= clamp(uCircle.z - distance(vAt, uCircle.xy) + .5, 0., 1.);
}
