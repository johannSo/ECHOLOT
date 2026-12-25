@tool
extends EditorScenePostImport
## Turns the pictures of an imported GLB into block-compressed ones with mip levels, inside the scene file, which Godot packs with zstd.
## Normal maps become BC5, everything else BC1, or BC3 with alpha. Set as import_script/path in the .glb.import file.

var materials := {}
var textures := {}

func _post_import(scene: Node) -> Object:
	walk(scene)
	return scene

func walk(n: Node) -> void:
	if n is MeshInstance3D and n.mesh:
		for s in n.mesh.get_surface_count():
			var m := n.mesh.surface_get_material(s) as BaseMaterial3D
			if m and not materials.has(m):
				materials[m] = true
				for p in BaseMaterial3D.TEXTURE_MAX:
					var t := m.get_texture(p)
					if t is ImageTexture:
						m.set_texture(p, packed(t, p))
	for c in n.get_children():
		walk(c)

func packed(t: ImageTexture, param: int) -> Texture2D:
	if textures.has(t):
		return textures[t]
	var img := t.get_image().duplicate() as Image
	if img.is_compressed() or img.get_width() % 4 or img.get_height() % 4:
		return t
	# glTF may wrap one picture in several textures, so recognise it by its contents.
	var key := hash(img.get_data())
	if not textures.has(key):
		var normal := param == BaseMaterial3D.TEXTURE_NORMAL
		var source := Image.COMPRESS_SOURCE_GENERIC
		if normal:
			source = Image.COMPRESS_SOURCE_NORMAL
		elif param == BaseMaterial3D.TEXTURE_ALBEDO or param == BaseMaterial3D.TEXTURE_EMISSION:
			source = Image.COMPRESS_SOURCE_SRGB
		img.generate_mipmaps(normal)
		img.compress(Image.COMPRESS_S3TC, source)
		var r := ImageTexture.create_from_image(img)
		r.resource_name = t.resource_name
		textures[key] = r
	textures[t] = textures[key]
	return textures[t]
