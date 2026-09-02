extends FogVolume

@export var texture_size: int = 128
@export var octaves: int = 3

@onready var universe_map_state : UniverseMapState = get_parent().get_parent().get_node("UniverseMapState")

@export var volume_size: Vector3 = Vector3(1.0, 1.0, 1.0)
@export var default_zoom: float = 1.0

@export var luminosity_multiplier: float = 1
@export var desaturated: bool = 0
@export var max_displayed_layer := 3

@export var update_on_start: bool = true
@export var auto_update: bool = false


var rd: RenderingDevice

var compute_shader: RID
var pipeline: RID

var density_texture: RID
var params_buffer: RID
var uniform_set: RID

var texture_3d_rd: Texture3DRD

var fog_material: ShaderMaterial
var is_initialized: bool = false
var dirty_flag: bool = false

func _ready() -> void:
	setup_fog_volume()
	setup_fog_material()
	rd = RenderingServer.get_rendering_device()
	print("RenderingDevice: ", rd.get_device_name())
	setup_compute_shader()
	if is_initialized and update_on_start:
		update_density_field()
	
func setup_fog_volume() -> void:
	shape = RenderingServer.FOG_VOLUME_SHAPE_BOX
	size = volume_size


func setup_fog_material() -> void:
	var shader := Shader.new()
	if desaturated:
		shader.code = """
			shader_type fog;

			uniform sampler3D volume_texture;
			uniform float brightness = 1.0;

			void fog() {
				vec4 data = texture(volume_texture, UVW);

				float density = data.a;

				DENSITY = density;
				EMISSION = data.rgb * density * brightness;
			}
		"""
	else:
		shader.code = """
			shader_type fog;

			uniform sampler3D volume_texture;
			uniform float brightness = 1.0;

			void fog() {
				vec4 data = texture(volume_texture, UVW);

				float density = data.a;
				
				data.b *= 0.7;
				data.g *= 0.9;

				DENSITY = density;
				EMISSION = data.rgb * density * brightness;
			}
		"""
	fog_material = ShaderMaterial.new()
	fog_material.shader = shader
	fog_material.set_shader_parameter("brightness", luminosity_multiplier)
	material = fog_material

func setup_compute_shader() -> void:
	var shader_file : RDShaderFile = load(
		"res://shaders/compute_filament.glsl"
	)
	var shader_spirv: RDShaderSPIRV = shader_file.get_spirv()
	compute_shader = rd.shader_create_from_spirv(shader_spirv)
	pipeline = rd.compute_pipeline_create(compute_shader)
	setup_texture()
	setup_params_buffer()
	setup_uniform_set()
	is_initialized = true

func setup_texture() -> void:
	var texture_format := RDTextureFormat.new()

	texture_format.texture_type = RenderingDevice.TEXTURE_TYPE_3D

	texture_format.width = texture_size
	texture_format.height = texture_size
	texture_format.depth = texture_size

	texture_format.format = (
		RenderingDevice.DATA_FORMAT_R16G16B16A16_SFLOAT
	)

	texture_format.usage_bits = (
		RenderingDevice.TEXTURE_USAGE_STORAGE_BIT |
		RenderingDevice.TEXTURE_USAGE_SAMPLING_BIT
	)
	density_texture = rd.texture_create(
		texture_format,
		RDTextureView.new()
	)
	# Expose the RenderingDevice texture to Godot's renderer.
	texture_3d_rd = Texture3DRD.new()
	texture_3d_rd.texture_rd_rid = density_texture

	fog_material.set_shader_parameter(
		"volume_texture",
		texture_3d_rd
	)

func setup_params_buffer() -> void:
	var buffer := PackedByteArray()
	var temp_int32 := PackedInt32Array([
		universe_map_state.universe_seed,
		octaves
	])
	
	var depth := universe_map_state.coord_layers.size()
	var physical_size := volume_size / pow(3.0, depth - 1) * default_zoom
	
	var origin := Vector3.ZERO
	for i in range(depth):
		origin += pow(3, -i) * Vector3(universe_map_state.coord_layers[i]) * default_zoom
	var temp_float32 := PackedFloat32Array([
		physical_size.x,
		physical_size.y,
		physical_size.z,
		origin.x,
		origin.y,
		origin.z,
	])
	buffer.append_array(
		temp_int32.to_byte_array()
	)
	buffer.append_array(
		temp_float32.to_byte_array()
	)
	params_buffer = rd.storage_buffer_create(
		buffer.size(),
		buffer
	)


# ============================================================
# Uniform Set
# ============================================================

func setup_uniform_set() -> void:
	var uniforms: Array[RDUniform] = []
	
	# Binding 0: image3D
	var texture_uniform := RDUniform.new()
	texture_uniform.uniform_type = (
		RenderingDevice.UNIFORM_TYPE_IMAGE
	)
	texture_uniform.binding = 0
	texture_uniform.add_id(density_texture)
	uniforms.append(texture_uniform)
	
	# Binding 1: parameter SSBO
	var buffer_uniform := RDUniform.new()
	buffer_uniform.uniform_type = (
		RenderingDevice.UNIFORM_TYPE_STORAGE_BUFFER
	)

	buffer_uniform.binding = 1
	buffer_uniform.add_id(params_buffer)
	uniforms.append(buffer_uniform)
	uniform_set = rd.uniform_set_create(
		uniforms,
		compute_shader,
		0
	)

func update_density_field() -> void:
	if not is_initialized or not visible:
		return

	update_params_buffer()

	var compute_list := rd.compute_list_begin()
	rd.compute_list_bind_compute_pipeline(compute_list, pipeline)
	rd.compute_list_bind_uniform_set(compute_list, uniform_set, 0)

	var workgroup_size := 8
	var groups := maxi(1, ceili(float(texture_size) / workgroup_size))
	rd.compute_list_dispatch(compute_list, groups, groups, groups)
	rd.compute_list_end()

func update_params_buffer() -> void:
	var buffer := PackedByteArray()

	var temp_int32 := PackedInt32Array([
		universe_map_state.universe_seed,
		octaves
	])
	
	var depth := universe_map_state.coord_layers.size()
	var physical_size := volume_size / pow(3.0, depth - 1) * default_zoom
	
	var origin := Vector3.ZERO
	for i in range(depth):
		origin += pow(3, -i) * Vector3(universe_map_state.coord_layers[i]) * default_zoom
	var temp_float32 := PackedFloat32Array([
		physical_size.x,
		physical_size.y,
		physical_size.z,
		origin.x,
		origin.y,
		origin.z,
	])

	buffer.append_array(
		temp_int32.to_byte_array()
	)

	buffer.append_array(
		temp_float32.to_byte_array()
	)

	rd.buffer_update(
		params_buffer,
		0,
		buffer.size(),
		buffer
	)

func cleanup() -> void:

	if not rd:
		return

	if uniform_set.is_valid():
		rd.free_rid(uniform_set)

	uniform_set = RID()


	if params_buffer.is_valid():
		rd.free_rid(params_buffer)

	params_buffer = RID()


	if density_texture.is_valid():
		rd.free_rid(density_texture)

	density_texture = RID()


	if pipeline.is_valid():
		rd.free_rid(pipeline)

	pipeline = RID()


	if compute_shader.is_valid():
		rd.free_rid(compute_shader)

	compute_shader = RID()


	is_initialized = false


func _exit_tree() -> void:
	cleanup()

func _process(_delta : float) -> void:
	if auto_update and is_initialized:
		update_density_field()

func _on_universe_map_state_universe_origin_changed() -> void:
	update_density_field()


func _on_universe_map_state_universe_layer_changed() -> void:
	if(universe_map_state.coord_layers.size()<=max_displayed_layer):
		visible = true
		update_density_field()
	else:
		visible = false
