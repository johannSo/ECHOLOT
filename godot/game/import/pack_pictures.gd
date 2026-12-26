@tool
extends EditorScenePostImport
## Turns the pictures of an imported GLB into block-compressed ones with mip levels, inside the scene file, which Godot packs with zstd.
## Normal maps become BC5, everything else BC1, or BC3 with alpha. The mip levels of colours are averaged as light. Set as import_script/path in the .glb.import file.
## The scattered rocks (all sets named in rock_pictures.gd) first get the gaps in their pictures filled, see rock_pictures.gd.

## Pictures with German writing also get an English version, see both_languages().

const RockPictures := preload("rock_pictures.gd")
const LABELS := "res://assets/labels_en/"
## src/render/labelsEn.ts: model, name of the picture inside, file with the English writing. "=" replaces the whole picture; the
## others are laid over it.
const ENGLISH := {
	"ship/cockpit.glb": {"panel_base": "=panel_base"},
	"ship/ship.glb": {"hull_base": "hull_base", "hull_orm": "hull_orm"},
	"ship/ship_lod1.glb": {"hull_base_lod": "hull_base_lod"},
	"astronaut/astronaut.glb": {"suit_hard_color": "suit_hard_color", "suit_hard_normal": "suit_hard_normal", "suit_display": "=suit_display"},
	"astronaut/astronaut_lod1.glb": {"suit_hard_color": "suit_hard_color_1k", "suit_hard_normal": "suit_hard_normal_1k", "suit_display": "=suit_display"},
	"astronaut/scanner.glb": {"suit_scan_color": "suit_scan_color", "scanner_screen": "=scanner_screen"},
	"props/capsule.glb": {"capsule_color": "capsule_color"},
	"props/capsule_interior.glb": {"capint_color": "capint_color"},
	"props/daedalus_station.glb": {"daedalus_graded": "daedalus_graded", "cabinet_graded": "cabinet_graded"},
	"props/lot_camp.glb": {"lotcamp_color": "lotcamp_color"},
	"props/nereus.glb": {"nereus_color": "nereus_color"},
	"props/knocker.glb": {"knocker_color": "knocker_color"},
}

var materials := {}
var textures := {}
var rocks := false
var written := {}

func _post_import(scene: Node) -> Object:
	rocks = RockPictures.MEAN.has(get_source_file().get_file().get_basename())
	walk(scene)
	for name: String in ENGLISH.get(model(), {}):
		if not written.has(name):
			push_error("%s: no picture called %s for its English labels" % [model(), name])
	return scene

func model() -> String:
	return get_source_file().trim_prefix("res://assets/")

## Writes a picture with writing in both languages as files of their own, compressed alike: <file>.en.res and <file>.de.res.
## Render/Labels.cs loads them when the language changes; the packed picture, which is German, remembers their name.
func both_languages(german: Image, name: String, normal: bool, source: int) -> String:
	var entry: String = ENGLISH.get(model(), {}).get(name, "")
	if entry == "":
		return ""
	written[name] = true
	var file := entry.trim_prefix("=")
	var over := Image.new()
	if over.load_webp_from_buffer(FileAccess.get_file_as_bytes(LABELS + file + ".webp")) != OK:
		push_error("no English labels: " + file)
		return ""
	var img := over
	if not entry.begins_with("="):
		img = german.duplicate() as Image
		img.clear_mipmaps()
		img.convert(Image.FORMAT_RGBA8)
		over.convert(Image.FORMAT_RGBA8)
		if over.get_size() != img.get_size():
			over.resize(img.get_width(), img.get_height())
		img.blend_rect(over, Rect2i(Vector2i.ZERO, img.get_size()), Vector2i.ZERO)
		img.convert(Image.FORMAT_RGB8)
	for version: Array in [["en", img], ["de", german.duplicate()]]:
		var picture: Image = version[1]
		levels(picture, normal, source)
		picture.compress(Image.COMPRESS_S3TC, source)
		ResourceSaver.save(picture, "%s%s.%s.res" % [LABELS, file, version[0]], ResourceSaver.FLAG_COMPRESS)
	return file

func levels(img: Image, normal: bool, source: int) -> void:
	if source == Image.COMPRESS_SOURCE_SRGB and img.get_format() in [Image.FORMAT_RGB8, Image.FORMAT_RGBA8]:
		RockPictures.linear_mipmaps(img)
	else:
		img.generate_mipmaps(normal)

func walk(n: Node) -> void:
	if n is MeshInstance3D and n.mesh:
		for s in n.mesh.get_surface_count():
			var m := n.mesh.surface_get_material(s) as BaseMaterial3D
			if m and not materials.has(m):
				materials[m] = true
				if rocks and m.albedo_texture:
					m.set_meta("mean", RockPictures.MEAN[get_source_file().get_file().get_basename()])
				for p in BaseMaterial3D.TEXTURE_MAX:
					var t := m.get_texture(p)
					if t is ImageTexture:
						m.set_texture(p, packed(t, p, m))
	for c in n.get_children():
		walk(c)

func packed(t: ImageTexture, param: int, m: BaseMaterial3D) -> Texture2D:
	if textures.has(t):
		return textures[t]
	var img := t.get_image().duplicate() as Image
	if img.is_compressed() or img.get_width() % 4 or img.get_height() % 4:
		return t
	# glTF may wrap one picture in several textures, so recognise it by its contents.
	var key := hash(img.get_data())
	if not textures.has(key):
		var normal := param == BaseMaterial3D.TEXTURE_NORMAL
		if rocks:
			if param == BaseMaterial3D.TEXTURE_ALBEDO:
				RockPictures.fill_colour(img, m.get_meta("mean"))
			else:
				RockPictures.fill_value(img, Color(.5, .5, 1) if normal else Color(1, .95, 0))
			img.convert(Image.FORMAT_RGB8)
		var source := Image.COMPRESS_SOURCE_GENERIC
		if normal:
			source = Image.COMPRESS_SOURCE_NORMAL
		elif param == BaseMaterial3D.TEXTURE_ALBEDO or param == BaseMaterial3D.TEXTURE_EMISSION:
			source = Image.COMPRESS_SOURCE_SRGB
		var label := both_languages(img, t.resource_name, normal, source)
		levels(img, normal, source)
		img.compress(Image.COMPRESS_S3TC, source)
		var r := ImageTexture.create_from_image(img)
		r.resource_name = t.resource_name
		if label != "":
			r.set_meta("labels", label)
		textures[key] = r
	textures[t] = textures[key]
	return textures[t]
