using Godot;

namespace StellarEvolution.UniverseMap;

public partial class FilamentFogVolume
{
    	private void SetupFogVolume()
	{
		Shape = Shape = RenderingServer.FogVolumeShape.Box;
		Size = VolumeSize;
	}

	private void SetupFogMaterial()
	{
		Shader shader = new();

		if (Desaturated)
		{
			shader.Code = """
				shader_type fog;
				uniform sampler3D volume_texture;
				uniform float brightness = 1.0;

				void fog() {
					vec4 data = texture(volume_texture, UVW);

					float density = data.a;

					DENSITY = density;
					EMISSION = data.rgb * density * brightness;
				}
			""";
		}
		else
		{
			shader.Code = """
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
				""";
		}

		_fogMaterial = new ShaderMaterial
		{
			Shader = shader
		};

		_fogMaterial.SetShaderParameter(
			"brightness",
			LuminosityMultiplier
		);

		Material = _fogMaterial;
	}
}