extends Label3D

@onready var universe_map_state : UniverseMapState = (
	get_parent()
	.get_node("UniverseMapState")
)

func _on_universe_map_state_universe_layer_changed() -> void:
	text = String.num(1350 / pow(3.0, universe_map_state.coord_layers.size() - 1), 2) + "Mpc"
