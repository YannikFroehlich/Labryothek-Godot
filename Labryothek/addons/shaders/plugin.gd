@tool
extends EditorPlugin
## Packs the shaders made ready by tools/shaders.sh into the Android version, where Godot looks for those of its shader baker.
## That one does not do: it needs a graphics card while exporting, and does not know the materials that are made in code.

class Packer extends EditorExportPlugin:
	const READY := "res://addons/shaders/ready"

	func _get_name() -> String:
		return "Shaders"

	func _export_begin(features: PackedStringArray, _debug: bool, _path: String, _flags: int) -> void:
		if not "mobile" in features:
			return
		if DirAccess.dir_exists_absolute(READY):
			pack("")
		else:
			push_warning("No shaders are ready (tools/shaders.sh): the first start will take twice as long")

	func pack(folder: String) -> void:
		for file in DirAccess.get_files_at(READY + folder):
			if file.ends_with(".cache"):
				add_file("res://.godot/shader_cache" + folder + "/" + file, FileAccess.get_file_as_bytes(READY + folder + "/" + file), false)
		for inner in DirAccess.get_directories_at(READY + folder):
			pack(folder + "/" + inner)

var packer := Packer.new()

func _enter_tree() -> void:
	add_export_plugin(packer)

func _exit_tree() -> void:
	remove_export_plugin(packer)
