extends Camera3D

@export var orbit_distance: float = 1.5
@export var rotation_speed: float = 1.5

var yaw: float = 0.0
var pitch: float = 0.0

func _ready() -> void:
	update_camera()

func _process(delta: float) -> void:
	var rotation_input := Vector2.ZERO

	if Input.is_key_pressed(KEY_A):
		rotation_input.x -= 1.0

	if Input.is_key_pressed(KEY_D):
		rotation_input.x += 1.0

	if Input.is_key_pressed(KEY_W):
		rotation_input.y += 1.0

	if Input.is_key_pressed(KEY_S):
		rotation_input.y -= 1.0

	yaw += rotation_input.x * rotation_speed * delta
	pitch += rotation_input.y * rotation_speed * delta

	# Prevent the camera from going upside-down.
	pitch = clamp(pitch, -PI / 2.0 + 0.01, PI / 2.0 - 0.01)

	update_camera()
	
func _input(event: InputEvent) -> void:
	if event is InputEventMouseButton:
		var mouse_event: InputEventMouseButton = event
		if mouse_event.button_index == MOUSE_BUTTON_WHEEL_UP:
			orbit_distance -= 0.1
			if(orbit_distance < 0.1):
				orbit_distance = 0.1
		elif mouse_event.button_index == MOUSE_BUTTON_WHEEL_DOWN:
			orbit_distance += 0.1

func update_camera() -> void:
	position = Vector3(
		cos(pitch) * sin(yaw),
		sin(pitch),
		cos(pitch) * cos(yaw)
	) * orbit_distance

	global_position = position

	look_at(Vector3.ZERO, Vector3.UP)
