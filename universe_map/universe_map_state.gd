class_name UniverseMapState extends Node
@export var coord_layers : Array[Vector3i] = [Vector3i.ZERO]

@export var universe_seed : int = 42

@export var maximum_layer: int = 4

@export var world_border: int = 1024

func set_origin(o: Vector3i) -> void:
	if(coord_layers.size()>=maximum_layer):
		return
	var tmp2 := coord_layers.duplicate()
	coord_layers[-1] = o
	
	renormalize_coord_layers()
	if coord_layers[0].abs().x > world_border || coord_layers[0].abs().y > world_border || coord_layers[0].abs().z > world_border:
		coord_layers = tmp2.duplicate()
		return
	print("Changed Origin to: ", coord_layers)
	universe_origin_changed.emit()

signal universe_origin_changed()
signal universe_layer_changed()

func go_to_previous_layer() -> void:
	if(coord_layers.size()>1): 
		coord_layers.pop_back()
		universe_layer_changed.emit()
	
func go_to_next_layer() -> void:
	if(coord_layers.size()>=maximum_layer):
		return
	coord_layers.push_back(Vector3i.ZERO)
		
	universe_layer_changed.emit()

func renormalize_coord_layers() -> void:
	if(coord_layers.is_empty()):
		return
	var carry := Vector3i.ZERO

	for i in range(coord_layers.size() - 1, 0, -1):
		var value := coord_layers[i] + carry

		for axis in range(3):
			if value[axis] > 1:
				value[axis] = -1
				carry[axis] = 1

			elif value[axis] < -1:
				value[axis] = 1
				carry[axis] = -1

			else:
				carry[axis] = 0

		coord_layers[i] = value
	coord_layers[0] += carry
