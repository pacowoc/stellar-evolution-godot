extends MeshInstance3D

@export var grid_size: int = 3
@export var cell_size: float = 1.0
@export var offset: float = 0.0
@export var line_color: Color = Color(0.4, 0.4, 0.4, 0.05)
@export var highlight: MeshInstance3D

@onready var universe_map_state : UniverseMapState = get_parent().get_node("UniverseMapState")

# Logical cell coordinate.
# The physical center cell is always (0, 0, 0).
var current_cell: Vector3i = Vector3i(999, 999, 999)


func _ready() -> void:
	generate_grid()


func _process(_delta: float) -> void:
	update_highlight()


func _input(event: InputEvent) -> void:
	if event is InputEventMouseButton:
		if (event as InputEventMouseButton).pressed and (event as InputEventMouseButton).button_index == MOUSE_BUTTON_LEFT:
			if current_cell != Vector3i(999, 999, 999):
				universe_map_state.set_origin(universe_map_state.coord_layers[universe_map_state.coord_layers.size()-1] + current_cell);

	if event is InputEventKey and (event as InputEventKey).pressed and not (event as InputEventKey).echo:
		if (event as InputEventKey).keycode == KEY_Q:
			universe_map_state.go_to_previous_layer()
		elif (event as InputEventKey).keycode == KEY_E:
			universe_map_state.go_to_next_layer()
	



func update_highlight() -> void:
	var camera := get_viewport().get_camera_3d()

	if not camera or not highlight:
		return

	var mouse_pos := get_viewport().get_mouse_position()

	var from := camera.project_ray_origin(mouse_pos)
	var dir := camera.project_ray_normal(mouse_pos)

	var hit : Variant = get_cell_from_ray(from, dir)

	if hit == null || universe_map_state.coord_layers.size() >= universe_map_state.maximum_layer:
		highlight.visible = false
		current_cell = Vector3i(999, 999, 999)
		return

	var cell: Vector3i = hit

	if cell != current_cell:
		current_cell = cell

		var origin := cell_to_origin(cell)

		highlight.global_position = origin
		highlight.visible = true


func get_cell_from_ray(from: Vector3, dir: Vector3) -> Variant:
	var total_size := grid_size * cell_size
	var start := -total_size / 2.0 + offset
	var end := start + total_size

	var best_t := INF
	var success : bool = false
	var best_point : Vector3

	var planes := [
		{
			"normal": Vector3.UP,
			"point": Vector3(0, start, 0)
		},
		{
			"normal": Vector3.DOWN,
			"point": Vector3(0, end, 0)
		},
		{
			"normal": Vector3.RIGHT,
			"point": Vector3(start, 0, 0)
		},
		{
			"normal": Vector3.LEFT,
			"point": Vector3(end, 0, 0)
		},
		{
			"normal": Vector3.FORWARD,
			"point": Vector3(0, 0, start)
		},
		{
			"normal": Vector3.BACK,
			"point": Vector3(0, 0, end)
		}
	]

	for p : Variant in planes:
		var normal: Vector3 = p.normal
		var point: Vector3 = p.point

		var denom := dir.dot(normal)

		if abs(denom) < 0.0001:
			continue

		var t := (point - from).dot(normal) / denom

		if t < 0.0 or t > best_t:
			continue

		var hit_point := from + dir * t

		if (
			hit_point.x >= start - 0.01
			and hit_point.x <= end + 0.01
			and hit_point.y >= start - 0.01
			and hit_point.y <= end + 0.01
			and hit_point.z >= start - 0.01
			and hit_point.z <= end + 0.01
		):
			best_t = t
			best_point = hit_point
			success = true

	if success:
		return world_to_cell(best_point)
	return null




func world_to_cell(world_pos: Vector3) -> Vector3i:
	var total_size := grid_size * cell_size

	var start := -total_size / 2.0 + offset

	var local := world_pos - Vector3(start, start, start)

	#
	var grid_cell := Vector3i(
		floori(local.x / cell_size),
		floori(local.y / cell_size),
		floori(local.z / cell_size)
	)
	
	@warning_ignore("integer_division")
	var center := grid_size / 2

	var logical_cell := grid_cell - Vector3i(center, center, center)

	# Clamp to valid logical coordinates.
	var min_cell := -center
	var max_cell := grid_size - center - 1

	logical_cell.x = clampi(logical_cell.x, min_cell, max_cell)
	logical_cell.y = clampi(logical_cell.y, min_cell, max_cell)
	logical_cell.z = clampi(logical_cell.z, min_cell, max_cell)

	return logical_cell


func cell_to_origin(cell: Vector3i) -> Vector3:
	return Vector3(
		(cell.x) * cell_size,
		(cell.y) * cell_size,
		(cell.z) * cell_size
	) + Vector3.ONE * offset


func generate_grid() -> void:
	var st := SurfaceTool.new()

	st.begin(Mesh.PRIMITIVE_LINES)
	st.set_color(line_color)

	var total_size := grid_size * cell_size
	var start := -total_size / 2.0 + offset

	# ============================================================
	# X direction lines
	# ============================================================

	for y in range(grid_size + 1):
		for z in range(grid_size + 1):
			var y_pos := start + y * cell_size
			var z_pos := start + z * cell_size

			st.add_vertex(
				Vector3(
					start,
					y_pos,
					z_pos
				)
			)

			st.add_vertex(
				Vector3(
					start + total_size,
					y_pos,
					z_pos
				)
			)

	# ============================================================
	# Y direction lines
	# ============================================================

	for x in range(grid_size + 1):
		for z in range(grid_size + 1):
			var x_pos := start + x * cell_size
			var z_pos := start + z * cell_size

			st.add_vertex(
				Vector3(
					x_pos,
					start,
					z_pos
				)
			)

			st.add_vertex(
				Vector3(
					x_pos,
					start + total_size,
					z_pos
				)
			)

	# ============================================================
	# Z direction lines
	# ============================================================

	for x in range(grid_size + 1):
		for y in range(grid_size + 1):
			var x_pos := start + x * cell_size
			var y_pos := start + y * cell_size

			st.add_vertex(
				Vector3(
					x_pos,
					y_pos,
					start
				)
			)

			st.add_vertex(
				Vector3(
					x_pos,
					y_pos,
					start + total_size
				)
			)

	# Create mesh.
	mesh = st.commit()

	# ============================================================
	# Material
	# ============================================================

	var mat := StandardMaterial3D.new()

	mat.vertex_color_use_as_albedo = true
	mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	mat.cull_mode = BaseMaterial3D.CULL_DISABLED

	material_override = mat
