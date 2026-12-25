uniform sampler2D texture;
uniform vec4 color;

void main() {
	vec4 pixel = texture2D(texture, gl_TexCoord[0].xy);
	if (pixel.a > 0.0) {
		gl_FragColor = vec4(color.rgb, color.a * gl_Color.a);
	} else {
		gl_FragColor = vec4(0.0, 0.0, 0.0, 0.0);
	}
}
