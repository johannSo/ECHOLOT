@tool
extends RefCounted
## Port of fillAtlas and meanLum in src/render/rocks.ts, done once at import. About half of the pictures of the scattered rocks
## is black where no triangle lies. In the coarse mip levels the black bleeds into the rocks and makes them too dark from
## afar, so the gaps are filled first.

## Mean linear brightness of the covered part, for the shader (uMean).
static func mean(colour: Image) -> float:
	var small := colour.duplicate() as Image
	small.convert(Image.FORMAT_RGB8)
	small.resize(48, 48, Image.INTERPOLATE_BILINEAR)
	var d := small.get_data()
	var sum := 0.0
	var n := 0
	for i in range(0, d.size(), 3):
		var l := (d[i] + d[i + 1] + d[i + 2]) / 765.0
		if l > .06:
			sum += pow(l, 2.2)
			n += 1
	return sum / n if n else .15

## Gaps in the colour take the hue of the surroundings with the mean brightness.
static func fill_colour(img: Image, brightness: float) -> void:
	img.convert(Image.FORMAT_RGBA8)
	var levels: Array[Image] = []
	var small := img.duplicate() as Image
	small.shrink_x2()
	for k in range(2, 8):
		small.shrink_x2()
		levels.append(small.duplicate())
	# One filler per block of 4 x 4, from the finest level that has any colour there.
	var bw := img.get_width() / 4
	var bh := img.get_height() / 4
	var filler := PackedInt32Array()
	filler.resize(bw * bh)
	for y in bh:
		for x in bw:
			var c := Color(brightness, brightness, brightness)
			for k in 6:
				var q := levels[k].get_pixel(x >> k, y >> k).srgb_to_linear()
				var s := (q.r + q.g + q.b) / 3.0
				if s > .004:
					c = Color(q.r * brightness / s, q.g * brightness / s, q.b * brightness / s)
					break
			filler[y * bw + x] = c.linear_to_srgb().to_abgr32()
	replace(img, 0xf8f8f8, filler)

## Gaps in the other pictures take a fixed value.
static func fill_value(img: Image, value: Color) -> void:
	img.convert(Image.FORMAT_RGBA8)
	var filler := PackedInt32Array()
	filler.resize((img.get_width() / 4) * (img.get_height() / 4))
	filler.fill(value.to_abgr32())
	replace(img, 0xfcfcfc, filler)

## A texel is a gap if none of the bits in mask are set.
static func replace(img: Image, mask: int, filler: PackedInt32Array) -> void:
	var w := img.get_width()
	var bw := w / 4
	var px := img.get_data().to_int32_array()
	for y in img.get_height():
		var row := y * w
		var blocks := (y >> 2) * bw
		for x in w:
			if px[row + x] & mask == 0:
				px[row + x] = filler[blocks + (x >> 2)]
	img.set_data(w, img.get_height(), false, Image.FORMAT_RGBA8, px.to_byte_array())
