extends SubViewportContainer

@onready var viewport: SubViewport = $SubViewport
@onready var display: TextureRect = $TextureRect

func _ready():
	display.texture = viewport.get_texture()
