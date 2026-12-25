uniform sampler2D texture;

// 16 columns x 9 rows (one per mail and glove level pair). Row 0 is the original colors, row N is what each original color becomes for palette N
uniform sampler2D paletteTexture;
uniform int palette;

const int colorCount = 16;
const float rowCount = 9.0;

void main() {
	vec4 pixel = texture2D(texture, gl_TexCoord[0].xy);
	vec4 result = pixel;

	if (pixel.a > 0.0 && palette > 0) {
		float originalV = 0.5 / rowCount;
		float replacementV = (float(palette) + 0.5) / rowCount;

		for (int i = 0; i < colorCount; i++) {
			float u = (float(i) + 0.5) / float(colorCount);
			vec4 original = texture2D(paletteTexture, vec2(u, originalV));

			// Transparent palette entries are unused slots, and must never match
			if (original.a > 0.0 && distance(pixel, original) < 0.002) {
				vec4 replacement = texture2D(paletteTexture, vec2(u, replacementV));
				result = vec4(replacement.rgb, pixel.a);
				break;
			}
		}
	}

	gl_FragColor = gl_Color * result;
}
