@tool
extends RefCounted
## Port of fillAtlas in src/render/rocks.ts, done once at import. About half of the pictures of the scattered rocks
## is black where no triangle lies. In the coarse mip levels the black bleeds into the rocks and makes them too dark from
## afar, so the gaps are filled first.

## uMean of the shader: mean linear brightness of the covered part, as measured by the browser version. Its canvas mixes some of
## the gaps in while shrinking the picture to 48 x 48, which no filter here repeats exactly. The look is tuned to these values.
## titan_cobbles was measured later with another graphics driver, which gives the four others within 0.8 %.
const MEAN := {"rocks_basalt": .027718, "rocks_ice": .279496, "rocks_lunar": .057176, "rocks_mars": .058258, "titan_cobbles": .100663}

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

## Mip levels of a colour picture (RGB8 or RGBA8, edges divisible by two down to the last ones) as the graphics card of the
## browser version makes them: averaged as light, alpha as it is. Image.generate_mipmaps averages the stored values, which
## makes everything with contrast darker in the coarse levels, rocks by 5 % and gear by up to 20 %.
static func linear_mipmaps(img: Image) -> void:
	var step := 4 if img.get_format() == Image.FORMAT_RGBA8 else 3
	var linear := PackedInt32Array()
	linear.resize(256)
	for i in 256:
		linear[i] = roundi(65535 * Color(i / 255.0, 0, 0).srgb_to_linear().r)
	# By a quarter of the light, so the darkest tones keep their steps.
	var stored := PackedByteArray()
	stored.resize(16385)
	for i in 16385:
		stored[i] = roundi(255 * Color(minf(1, i * 4 / 65535.0), 0, 0).linear_to_srgb().r)
	var w := img.get_width()
	var h := img.get_height()
	var all := img.get_data()
	var level := PackedInt32Array()
	while w > 1 or h > 1:
		var nw := maxi(1, w / 2)
		var nh := maxi(1, h / 2)
		var rows := mini(nh, 64)
		var strips := []
		strips.resize(rows)
		var first := all if level.is_empty() else PackedByteArray()
		# In rows on all cores: pictures have up to 16 million texels.
		var work := func(k: int) -> void:
			strips[k] = strip(first, level, linear, stored, w, h, nw, nh * k / rows, nh * (k + 1) / rows, step)
		WorkerThreadPool.wait_for_group_task_completion(WorkerThreadPool.add_group_task(work, rows, -1, true))
		var next := PackedInt32Array()
		var bytes := PackedByteArray()
		for s: Array in strips:
			next.append_array(s[0])
			bytes.append_array(s[1])
		all.append_array(bytes)
		level = next
		w = nw
		h = nh
	img.set_data(img.get_width(), img.get_height(), true, img.get_format(), all)

## Rows of the next level: the light of each channel, and the bytes to store. level is empty at first, then first is read.
static func strip(first: PackedByteArray, level: PackedInt32Array, linear: PackedInt32Array, stored: PackedByteArray, w: int, h: int, nw: int, from: int, to: int, step: int) -> Array:
	var right := step if w > 1 else 0
	var below := w * step if h > 1 else 0
	var next := PackedInt32Array()
	next.resize(nw * (to - from) * step)
	var bytes := PackedByteArray()
	bytes.resize(next.size())
	var o := 0
	for y in range(from, to):
		var i := y * 2 * w * step
		for x in nw:
			for c in step:
				var mean: int
				if c == 3:
					if first.is_empty():
						mean = (level[i] + level[i + right] + level[i + below] + level[i + right + below] + 2) >> 2
					else:
						mean = (first[i] + first[i + right] + first[i + below] + first[i + right + below]) * 257 >> 2
					bytes[o] = (mean + 128) / 257
				else:
					if first.is_empty():
						mean = (level[i] + level[i + right] + level[i + below] + level[i + right + below] + 2) >> 2
					else:
						mean = (linear[first[i]] + linear[first[i + right]] + linear[first[i + below]] + linear[first[i + right + below]] + 2) >> 2
					bytes[o] = stored[(mean + 2) >> 2]
				next[o] = mean
				o += 1
				i += 1
			i += step
	return [next, bytes]
