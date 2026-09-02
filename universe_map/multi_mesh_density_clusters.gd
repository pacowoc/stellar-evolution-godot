extends MultiMeshInstance3D

@export_category("Region")
@export var region_size: float = 100.0
@export var cells_per_axis: int = 27
@export var volume_size := Vector3.ONE
@export var default_zoom: float = 1.0

@export_category("Density Sampling")
@export var octaves: int = 3
@export_range(0.0, 1.0, 0.001) var density_threshold := 0.05
@export var density_power := 2.5
@export_range(0.0, 1.0, 0.001) var max_cluster_probability := 1.0

@export_category("Cluster Generation")
@export var min_radius := 0.5
@export var radius_decay := 0.2
@export var max_radius := 3.0
@export_range(0.0, 1.0, 0.01) var position_jitter := 1.0

@export_category("Cluster Shape")
@export var min_elongation := 1.0
@export var max_elongation := 2.5

@export_category("Filament Alignment")
@export_range(0.0, 1.0, 0.01) var alignment_strength := 0.7

@export_category("Sphere")
@export_range(4, 64, 1) var sphere_radial_segments := 12
@export_range(2, 32, 1) var sphere_rings := 6

@export_category("Rendering")
@export var emission_multiplier := 5.0
@export var cluster_color := Color(1.0, 0.754, 0.396)
@export var cluster_color2 := Color.WHITE
@export var cluster_color3 := Color(0.479, 0.864, 1.0)

@export_category("Picking")
@export var picking_min_layer := 4
@export var picking_highlight_color := Color.RED
@export var picking_radius_multiplier := 1.0

const CLUSTER_START_LAYER := 3
const CLUSTER_START_INDEX := CLUSTER_START_LAYER - 1

const CHUNK_RADIUS := 1
const CHUNK_DIAMETER := 3
const WORKGROUP_SIZE := 8

const CLUSTER_GPU_STRIDE := 64
const CLUSTER_COUNT_SIZE := 4

@onready var universe_map_state: UniverseMapState = get_parent().get_parent().get_node("UniverseMapState")

var rd: RenderingDevice
var compute_shader: RID
var pipeline: RID
var cluster_buffer: RID
var cluster_count_buffer: RID
var params_buffer: RID
var uniform_set: RID

var sphere_mesh: SphereMesh
var cluster_material: ShaderMaterial

var cluster_chunks: Dictionary = {}
var active_chunk_coordinate := Vector3i.ZERO

var instance_cluster_lookup: Array[Dictionary] = []
var hovered_cluster_index := -1
var is_initialized := false

class Cluster:
	var position: Vector3
	var radius: float
	var orientation: Quaternion
	var elongation: float
	var location: Array[Vector3i]
	var chunk_coordinate: Vector3i

	func _init(
		p_position: Vector3,
		p_radius: float,
		p_orientation: Quaternion,
		p_elongation: float,
		p_location: Array[Vector3i],
		p_chunk_coordinate: Vector3i
	) -> void:
		position = p_position
		radius = p_radius
		orientation = p_orientation
		elongation = p_elongation
		location = p_location
		chunk_coordinate = p_chunk_coordinate

func _ready() -> void:
	visible = false
	setup_mesh()

	rd = RenderingServer.create_local_rendering_device()

	if rd == null:
		push_error("GalaxyClusterMultiMesh: RenderingDevice unavailable.")
		return

	print("GalaxyClusterMultiMesh GPU: ", rd.get_device_name())

	setup_compute_shader()

	if not pipeline.is_valid():
		push_error("GalaxyClusterMultiMesh: Compute pipeline initialization failed.")
		return

	is_initialized = true
	update_layer()

func _exit_tree() -> void:
	cleanup()

func _process(_delta: float) -> void:
	if get_current_layer() < picking_min_layer:
		hovered_cluster_index = -1
		return

	if visible:
		update_hover()
	else:
		hovered_cluster_index = -1

func get_current_layer() -> int:
	return universe_map_state.coord_layers.size()

func get_zoom_factor() -> float:
	var layer := get_current_layer()

	if layer <= CLUSTER_START_LAYER:
		return 1.0

	return pow(3.0, layer - CLUSTER_START_LAYER)

func get_absolute_layer3_coordinate() -> Vector3i:
	if universe_map_state.coord_layers.size() < CLUSTER_START_LAYER:
		return Vector3i.ZERO

	var result := Vector3i.ZERO

	for i in range(CLUSTER_START_LAYER):
		var coordinate: Vector3i = universe_map_state.coord_layers[i]
		var exponent := CLUSTER_START_INDEX - i
		var scale_factor := int(pow(3.0, exponent))

		result += coordinate * scale_factor

	return result

func get_current_chunk_coordinate() -> Vector3i:
	return get_absolute_layer3_coordinate()

func get_required_chunk_coordinates(
	center: Vector3i
) -> Array[Vector3i]:
	var result: Array[Vector3i] = []

	for z in range(-CHUNK_RADIUS, CHUNK_RADIUS + 1):
		for y in range(-CHUNK_RADIUS, CHUNK_RADIUS + 1):
			for x in range(-CHUNK_RADIUS, CHUNK_RADIUS + 1):
				result.append(
					center + Vector3i(x, y, z)
				)

	return result

func update_chunk_window() -> void:
	var new_center := get_current_chunk_coordinate()

	if (
		not cluster_chunks.is_empty()
		and new_center == active_chunk_coordinate
	):
		return

	var required := get_required_chunk_coordinates(new_center)
	var required_set: Dictionary = {}

	for chunk_coordinate in required:
		required_set[chunk_coordinate] = true

		if not cluster_chunks.has(chunk_coordinate):
			print(
				"GalaxyClusterMultiMesh: generating chunk ",
				chunk_coordinate
			)

			cluster_chunks[chunk_coordinate] = generate_chunk(
				chunk_coordinate
			)

	for old_coordinate : Vector3i in cluster_chunks.keys():
		if not required_set.has(old_coordinate):
			cluster_chunks.erase(old_coordinate)

	active_chunk_coordinate = new_center

	print(
		"GalaxyClusterMultiMesh: active chunk = ",
		active_chunk_coordinate,
		" | cached chunks = ",
		cluster_chunks.size()
	)

	rebuild()

func update_layer() -> void:
	if get_current_layer() < CLUSTER_START_LAYER:
		visible = false

		if multimesh:
			multimesh.instance_count = 0

		cluster_chunks.clear()
		instance_cluster_lookup.clear()

		return

	update_chunk_window()
	update_cluster_transform()

	visible = true

func refresh() -> void:
	if get_current_layer() < CLUSTER_START_LAYER:
		visible = false

		if multimesh:
			multimesh.instance_count = 0

		cluster_chunks.clear()
		instance_cluster_lookup.clear()
		hovered_cluster_index = -1

		return

	if hovered_cluster_index != -1:
		set_cluster_hovered(
			hovered_cluster_index,
			false
		)

	hovered_cluster_index = -1

	update_chunk_window()
	update_cluster_transform()

	visible = true

func get_layer_3_relative_coordinate() -> Vector3:
	var result := Vector3.ZERO
	var layer_3_index := CLUSTER_START_INDEX

	for i in range(
		layer_3_index + 1,
		universe_map_state.coord_layers.size()
	):
		var coordinate: Vector3i = (
			universe_map_state.coord_layers[i]
		)

		var scale_factor := pow(
			3.0,
			-(i - layer_3_index)
		)

		result += (
			Vector3(coordinate) *
			scale_factor
		)

	return result

func update_cluster_transform() -> void:
	if get_current_layer() < CLUSTER_START_LAYER:
		return

	var zoom := get_zoom_factor()
	var offset := get_layer_3_relative_coordinate()

	position = -offset * zoom
	scale = Vector3.ONE * zoom

func hash_combine(a: int, b: int) -> int:
	var h := a

	h ^= b * 0x9E3779B9
	h ^= h >> 16
	h *= 0x85EBCA6B
	h ^= h >> 13
	h *= 0xC2B2AE35
	h ^= h >> 16

	return h

func get_chunk_seed(
	chunk_coordinate: Vector3i
) -> int:
	var h: int = universe_map_state.universe_seed

	h = hash_combine(
		h,
		chunk_coordinate.x
	)

	h = hash_combine(
		h,
		chunk_coordinate.y
	)

	h = hash_combine(
		h,
		chunk_coordinate.z
	)

	return h

func setup_mesh() -> void:
	sphere_mesh = SphereMesh.new()

	sphere_mesh.radius = 1.0
	sphere_mesh.height = 2.0
	sphere_mesh.radial_segments = sphere_radial_segments
	sphere_mesh.rings = sphere_rings

	cluster_material = create_material()

	if cluster_material != null:
		sphere_mesh.material = cluster_material

	var mesh := MultiMesh.new()

	mesh.transform_format = MultiMesh.TRANSFORM_3D
	mesh.use_colors = true
	mesh.mesh = sphere_mesh

	var maximum_zoom := pow(3.0, 10.0)

	var normalized_radius := (
		max_radius /
		region_size *
		maximum_zoom
	)

	var half_extent := (
		1.5 +
		normalized_radius *
		max_elongation
	)

	mesh.custom_aabb = AABB(
		-Vector3.ONE * half_extent,
		Vector3.ONE * half_extent * 2.0
	)

	multimesh = mesh

func create_material() -> ShaderMaterial:
	var shader := load(
		"res://shaders/galaxy_cluster.gdshader"
	) as Shader

	if shader == null:
		push_error(
			"GalaxyClusterMultiMesh: Failed to load galaxy_cluster.gdshader"
		)
		return null

	var material := ShaderMaterial.new()
	material.shader = shader

	material.set_shader_parameter(
		"emission_multiplier",
		emission_multiplier
	)

	material.set_shader_parameter(
		"solid_alpha",
		0.4
	)

	return material

func setup_compute_shader() -> void:
	var shader_file: RDShaderFile = load(
		"res://shaders/compute_clusters.glsl"
	)

	if shader_file == null:
		push_error(
			"GalaxyClusterMultiMesh: Failed to load compute_clusters.glsl"
		)
		return

	var spirv: RDShaderSPIRV = (
		shader_file.get_spirv()
	)

	if spirv == null:
		push_error(
			"GalaxyClusterMultiMesh: Failed to compile compute shader."
		)
		return

	compute_shader = rd.shader_create_from_spirv(
		spirv
	)

	if not compute_shader.is_valid():
		push_error(
			"GalaxyClusterMultiMesh: Failed to create compute shader."
		)
		return

	pipeline = rd.compute_pipeline_create(
		compute_shader
	)

	if not pipeline.is_valid():
		push_error(
			"GalaxyClusterMultiMesh: Failed to create compute pipeline."
		)
		return

	setup_cluster_buffers()
	setup_params_buffer()
	setup_uniform_set()

func setup_cluster_buffers() -> void:
	var max_clusters := (
		cells_per_axis ** 3
	)

	cluster_buffer = rd.storage_buffer_create(
		max_clusters *
		CLUSTER_GPU_STRIDE
	)

	cluster_count_buffer = rd.storage_buffer_create(
		CLUSTER_COUNT_SIZE,
		PackedInt32Array([0]).to_byte_array()
	)

	if not cluster_buffer.is_valid():
		push_error(
			"GalaxyClusterMultiMesh: Failed to create cluster buffer."
	)

	if not cluster_count_buffer.is_valid():
		push_error(
			"GalaxyClusterMultiMesh: Failed to create cluster count buffer."
	)

func setup_params_buffer() -> void:
	var data := create_compute_params(
		Vector3i.ZERO
	)

	params_buffer = rd.storage_buffer_create(
		data.size(),
		data
	)

	if not params_buffer.is_valid():
		push_error(
			"GalaxyClusterMultiMesh: Failed to create parameter buffer."
		)

func create_compute_params(
	chunk_coordinate: Vector3i
) -> PackedByteArray:
	var buffer := PackedByteArray()

	var physical_size := (
		volume_size /
		pow(3.0, CLUSTER_START_LAYER - 1) *
		default_zoom
	)

	var basic := PackedInt32Array([
		universe_map_state.universe_seed,
		octaves,
		cells_per_axis,
		0
	])

	var chunk := PackedInt32Array([
		chunk_coordinate.x,
		chunk_coordinate.y,
		chunk_coordinate.z,
		0
	])

	var volume := PackedFloat32Array([
		physical_size.x,
		physical_size.y,
		physical_size.z,
		0.0
	])

	var origin_data := PackedFloat32Array([
		0.0,
		0.0,
		0.0,
		0.0
	])

	var generation := PackedFloat32Array([
		position_jitter,
		0.0,
		0.0,
		0.0
	])

	var density := PackedFloat32Array([
		density_threshold,
		density_power,
		max_cluster_probability,
		0.0
	])

	var radius := PackedFloat32Array([
		min_radius,
		radius_decay,
		max_radius,
		0.0
	])

	var shape := PackedFloat32Array([
		min_elongation,
		max_elongation,
		0.0,
		0.0
	])

	var alignment := PackedFloat32Array([
		alignment_strength,
		0.0,
		0.0,
		0.0
	])

	buffer.append_array(
		basic.to_byte_array()
	)

	buffer.append_array(
		chunk.to_byte_array()
	)

	buffer.append_array(
		volume.to_byte_array()
	)

	buffer.append_array(
		origin_data.to_byte_array()
	)

	buffer.append_array(
		generation.to_byte_array()
	)

	buffer.append_array(
		density.to_byte_array()
	)

	buffer.append_array(
		radius.to_byte_array()
	)

	buffer.append_array(
		shape.to_byte_array()
	)

	buffer.append_array(
		alignment.to_byte_array()
	)

	return buffer

func setup_uniform_set() -> void:
	var uniforms: Array[RDUniform] = []

	var cluster_uniform := RDUniform.new()

	cluster_uniform.uniform_type = (
		RenderingDevice.UNIFORM_TYPE_STORAGE_BUFFER
	)

	cluster_uniform.binding = 0
	cluster_uniform.add_id(cluster_buffer)

	uniforms.append(cluster_uniform)

	var params_uniform := RDUniform.new()

	params_uniform.uniform_type = (
		RenderingDevice.UNIFORM_TYPE_STORAGE_BUFFER
	)

	params_uniform.binding = 1
	params_uniform.add_id(params_buffer)

	uniforms.append(params_uniform)

	var count_uniform := RDUniform.new()

	count_uniform.uniform_type = (
		RenderingDevice.UNIFORM_TYPE_STORAGE_BUFFER
	)

	count_uniform.binding = 2
	count_uniform.add_id(cluster_count_buffer)

	uniforms.append(count_uniform)

	uniform_set = rd.uniform_set_create(
		uniforms,
		compute_shader,
		0
	)

	if not uniform_set.is_valid():
		push_error(
			"GalaxyClusterMultiMesh: Failed to create uniform set."
		)

func generate_chunk_gpu(
	chunk_coordinate: Vector3i
) -> PackedByteArray:
	var params := create_compute_params(
		chunk_coordinate
	)

	rd.buffer_update(
		params_buffer,
		0,
		params.size(),
		params
	)

	var zero := PackedInt32Array([
		0
	]).to_byte_array()

	rd.buffer_update(
		cluster_count_buffer,
		0,
		CLUSTER_COUNT_SIZE,
		zero
	)

	var list := rd.compute_list_begin()

	rd.compute_list_bind_compute_pipeline(
		list,
		pipeline
	)

	rd.compute_list_bind_uniform_set(
		list,
		uniform_set,
		0
	)

	var groups := maxi(
		1,
		ceili(
			float(cells_per_axis) /
			WORKGROUP_SIZE
		)
	)

	rd.compute_list_dispatch(
		list,
		groups,
		groups,
		groups
	)

	rd.compute_list_end()

	var count_data := rd.buffer_get_data(
		cluster_count_buffer
	)

	if count_data.size() < CLUSTER_COUNT_SIZE:
		push_error(
			"GalaxyClusterMultiMesh: Failed to read cluster count."
		)

		return PackedByteArray()

	var cluster_count := count_data.decode_u32(0)

	if cluster_count == 0:
		return PackedByteArray()

	var max_clusters := (
		cells_per_axis ** 3
	)

	if cluster_count > max_clusters:
		push_error(
			"GalaxyClusterMultiMesh: GPU cluster count exceeded buffer capacity."
		)

		cluster_count = max_clusters

	return rd.buffer_get_data(
		cluster_buffer,
		0,
		cluster_count *
		CLUSTER_GPU_STRIDE
	)

func generate_chunk(
	chunk_coordinate: Vector3i
) -> Array[Cluster]:
	print(
		"GalaxyClusterMultiMesh: generating ",
		chunk_coordinate
	)

	var result: Array[Cluster] = []

	var data := generate_chunk_gpu(
		chunk_coordinate
	)

	if data.is_empty():
		return result

	@warning_ignore("integer_division")
	var cluster_count: int = (
		data.size() /
		CLUSTER_GPU_STRIDE
	)

	result.resize(cluster_count)

	for i in range(cluster_count):
		var offset := (
			i *
			CLUSTER_GPU_STRIDE
		)

		var cluster_position := Vector3(
			data.decode_float(offset + 0),
			data.decode_float(offset + 4),
			data.decode_float(offset + 8)
		)

		var radius := data.decode_float(
			offset + 12
		)

		var elongation := data.decode_float(
			offset + 16
		)

		var orientation := Quaternion(
			data.decode_float(offset + 32),
			data.decode_float(offset + 36),
			data.decode_float(offset + 40),
			data.decode_float(offset + 44)
		)

		var cell_location := Vector3i(
			data.decode_s32(offset + 48),
			data.decode_s32(offset + 52),
			data.decode_s32(offset + 56)
		)

		var full_location: Array[Vector3i] = (
			universe_map_state.coord_layers.duplicate()
		)

		while full_location.size() < CLUSTER_START_LAYER:
			full_location.append(
				Vector3i.ZERO
			)

		full_location.append(
			cell_location
		)

		result[i] = Cluster.new(
			cluster_position,
			radius,
			orientation,
			elongation,
			full_location,
			chunk_coordinate
		)

	return result

func rebuild() -> void:
	if not is_initialized or multimesh == null:
		return

	instance_cluster_lookup.clear()

	var total_count := 0

	for chunk_coordinate : Vector3i in cluster_chunks:
		var chunk_clusters: Array[Cluster] = (
			cluster_chunks[chunk_coordinate]
		)

		total_count += chunk_clusters.size()

	multimesh.instance_count = total_count

	if total_count == 0:
		return

	var instance_index := 0

	for chunk_coordinate : Vector3i in cluster_chunks:
		var chunk_clusters: Array[Cluster] = (
			cluster_chunks[chunk_coordinate]
		)

		var relative_chunk : Vector3i = (
			chunk_coordinate -
			active_chunk_coordinate
		)

		var chunk_offset := Vector3(
			relative_chunk
		)

		for cluster_index in range(
			chunk_clusters.size()
		):
			var cluster: Cluster = (
				chunk_clusters[cluster_index]
			)

			var radius := (
				cluster.radius /
				region_size
			)

			var cluster_basis := Basis().scaled(
				Vector3(
					radius,
					radius,
					radius *
					cluster.elongation
				)
			)

			cluster_basis = (
				Basis(cluster.orientation) *
				cluster_basis
			)

			var local_position := (
				chunk_offset +
				cluster.position
			)

			multimesh.set_instance_transform(
				instance_index,
				Transform3D(
					cluster_basis,
					local_position
				)
			)

			multimesh.set_instance_color(
				instance_index,
				get_cluster_base_color(
					cluster.radius
				)
			)

			instance_cluster_lookup.append({
				"chunk": chunk_coordinate,
				"cluster_index": cluster_index
			})

			instance_index += 1

func get_cluster_base_color(
	radius: float
) -> Color:
	if radius > 1.0:
		return cluster_color

	if radius > 0.7:
		return cluster_color2

	return cluster_color3

func update_hover() -> void:
	var viewport := get_viewport()
	var camera := viewport.get_camera_3d()

	if camera == null:
		return

	var mouse := viewport.get_mouse_position()

	var result := find_nearest_cluster(
		camera.project_ray_origin(mouse),
		camera.project_ray_normal(mouse)
	)

	var new_index: int = result["index"]

	if new_index == hovered_cluster_index:
		return

	if hovered_cluster_index != -1:
		set_cluster_hovered(
			hovered_cluster_index,
			false
		)

	if new_index != -1:
		set_cluster_hovered(
			new_index,
			true
		)

	hovered_cluster_index = new_index

func find_nearest_cluster(
	ray_origin: Vector3,
	ray_direction: Vector3
) -> Dictionary:
	var nearest_index := -1
	var nearest_distance := INF

	var world_scale: Vector3 = (
		global_transform.basis.get_scale()
	)

	var max_scale: float = max(
		world_scale.x,
		max(
			world_scale.y,
			world_scale.z
		)
	)

	for instance_index in range(
		instance_cluster_lookup.size()
	):
		var lookup := (
			instance_cluster_lookup[instance_index]
		)

		var chunk_coordinate: Vector3i = (
			lookup["chunk"]
		)

		var cluster_index: int = (
			lookup["cluster_index"]
		)

		var cluster: Cluster = (
			cluster_chunks[chunk_coordinate][cluster_index]
		)

		var relative_chunk := (
			chunk_coordinate -
			active_chunk_coordinate
		)

		var local_position := (
			Vector3(relative_chunk) +
			cluster.position
		)

		var center := to_global(
			local_position
		)

		var radius: float = (
			cluster.radius *
			max(1.0, cluster.elongation) /
			region_size *
			max_scale *
			picking_radius_multiplier
		)

		var distance := ray_sphere_intersection(
			ray_origin,
			ray_direction,
			center,
			radius
		)

		if (
			distance >= 0.0
			and distance < nearest_distance
		):
			nearest_distance = distance
			nearest_index = instance_index

	return {
		"index": nearest_index,
		"distance": nearest_distance
	}

func ray_sphere_intersection(
	ray_origin: Vector3,
	ray_direction: Vector3,
	center: Vector3,
	radius: float
) -> float:
	var oc := (
		ray_origin -
		center
	)

	var a := ray_direction.dot(
		ray_direction
	)

	var b := 2.0 * oc.dot(
		ray_direction
	)

	var c := (
		oc.dot(oc) -
		radius * radius
	)

	var discriminant := (
		b * b -
		4.0 * a * c
	)

	if discriminant < 0.0:
		return -1.0

	var sqrt_d := sqrt(
		discriminant
	)

	var t1 := (
		-b - sqrt_d
	) / (2.0 * a)

	var t2 := (
		-b + sqrt_d
	) / (2.0 * a)

	if t2 < 0.0:
		return -1.0

	return (
		t1
		if t1 >= 0.0
		else t2
	)

func set_cluster_hovered(
	index: int,
	hovered: bool
) -> void:
	if (
		index < 0
		or index >= multimesh.instance_count
	):
		return

	var lookup := (
		instance_cluster_lookup[index]
	)

	var chunk_coordinate: Vector3i = (
		lookup["chunk"]
	)

	var cluster_index: int = (
		lookup["cluster_index"]
	)

	var cluster: Cluster = (
		cluster_chunks[chunk_coordinate][cluster_index]
	)

	multimesh.set_instance_color(
		index,
		picking_highlight_color
		if hovered
		else get_cluster_base_color(
			cluster.radius
		)
	)

func report_cluster(
	instance_index: int
) -> void:
	if (
		instance_index < 0
		or instance_index >= instance_cluster_lookup.size()
	):
		return

	var lookup := (
		instance_cluster_lookup[instance_index]
	)

	var chunk_coordinate: Vector3i = (
		lookup["chunk"]
	)

	var cluster_index: int = (
		lookup["cluster_index"]
	)

	var cluster: Cluster = (
		cluster_chunks[chunk_coordinate][cluster_index]
	)

	print("========================================")
	print("Galaxy Cluster Selected")
	print("========================================")
	print(
		"MultiMesh Instance: ",
		instance_index
	)
	print(
		"Absolute Chunk: ",
		chunk_coordinate
	)
	print(
		"Cluster Index: ",
		cluster_index
	)
	print(
		"Local position: ",
		cluster.position
	)
	print(
		"Hierarchical location: ",
		cluster.location
	)
	print(
		"Radius: ",
		cluster.radius
	)
	print(
		"Elongation: ",
		cluster.elongation
	)
	print(
		"Orientation: ",
		cluster.orientation
	)
	print("========================================")

func _unhandled_input(
	event: InputEvent
) -> void:
	if get_current_layer() < picking_min_layer:
		return

	if (
		event is InputEventMouseButton
		and (
			event as InputEventMouseButton
		).button_index == MOUSE_BUTTON_LEFT
		and (
			event as InputEventMouseButton
		).pressed
		and hovered_cluster_index != -1
	):
		report_cluster(
			hovered_cluster_index
		)

func _on_universe_map_state_universe_origin_changed() -> void:
	refresh()

func _on_universe_map_state_universe_layer_changed() -> void:
	if hovered_cluster_index != -1:
		set_cluster_hovered(
			hovered_cluster_index,
			false
		)

	hovered_cluster_index = -1
	refresh()

func cleanup() -> void:
	if rd == null:
		return

	rd.submit()
	rd.sync()

	for resource: RID in [
		uniform_set,
		cluster_buffer,
		cluster_count_buffer,
		params_buffer,
		pipeline,
		compute_shader
	]:
		if resource.is_valid():
			rd.free_rid(resource)

	uniform_set = RID()
	cluster_buffer = RID()
	cluster_count_buffer = RID()
	params_buffer = RID()
	pipeline = RID()
	compute_shader = RID()

	cluster_chunks.clear()
	instance_cluster_lookup.clear()

	is_initialized = false
