using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Godot;
using LucioO.Pet.Logic;

namespace LucioO.Pet.View.Sprites;

/// <summary>
/// A character loaded from a folder: manifest.json plus transparent PNG frames (see tools/make_pack.py).
/// Frames are loaded from disk at runtime, so packs live outside the Godot project's imported resources.
/// </summary>
public sealed class CharacterPack
{
	private readonly Dictionary<string, Texture2D[]> _animations;

	private CharacterPack(string name, float height, float fps, bool facesRight, bool proceduralBob,
		Dictionary<string, Texture2D[]> animations)
	{
		Name = name;
		Height = height;
		Fps = fps;
		FacesRight = facesRight;
		ProceduralBob = proceduralBob;
		_animations = animations;
	}

	public string Name { get; }
	/// <summary>On-screen height in body radii.</summary>
	public float Height { get; }
	public float Fps { get; }
	/// <summary>Whether the art looks toward +X as drawn; the view flips it to match travel.</summary>
	public bool FacesRight { get; }
	/// <summary>Add a skating bob in code, for packs with too few frames to animate on their own.</summary>
	public bool ProceduralBob { get; }

	/// <summary>Frames for a motion state, falling back to the riding animation when a state has none.</summary>
	public Texture2D[] FramesFor(Locomotion locomotion)
	{
		string key = locomotion switch
		{
			Locomotion.Airborne => "airborne",
			Locomotion.Landing => "landing",
			Locomotion.Dragged => "dragged",
			_ => "wall_ride",
		};
		return _animations.TryGetValue(key, out Texture2D[]? frames) ? frames : _animations["wall_ride"];
	}

	public static CharacterPack Load(string directory)
	{
		string manifestPath = Path.Combine(directory, "manifest.json");
		using JsonDocument manifest = JsonDocument.Parse(File.ReadAllText(manifestPath));
		JsonElement root = manifest.RootElement;

		var animations = new Dictionary<string, Texture2D[]>();
		var cache = new Dictionary<string, Texture2D>();
		foreach (JsonProperty animation in root.GetProperty("animations").EnumerateObject())
		{
			var frames = new List<Texture2D>();
			foreach (JsonElement file in animation.Value.EnumerateArray())
			{
				string name = file.GetString() ?? throw new InvalidDataException($"Empty frame name in {animation.Name}.");
				if (!cache.TryGetValue(name, out Texture2D? texture))
				{
					texture = LoadTexture(Path.Combine(directory, name));
					cache[name] = texture;
				}
				frames.Add(texture);
			}
			if (frames.Count > 0)
			{
				animations[animation.Name] = frames.ToArray();
			}
		}
		if (!animations.ContainsKey("wall_ride"))
		{
			throw new InvalidDataException($"{manifestPath} needs at least a \"wall_ride\" animation.");
		}

		return new CharacterPack(
			root.TryGetProperty("name", out JsonElement n) ? n.GetString() ?? "pack" : "pack",
			root.TryGetProperty("height", out JsonElement h) ? h.GetSingle() : 2.6f,
			root.TryGetProperty("fps", out JsonElement f) ? f.GetSingle() : 8f,
			!root.TryGetProperty("faces", out JsonElement faces) || faces.GetString() != "left",
			!root.TryGetProperty("procedural_bob", out JsonElement bob) || bob.GetBoolean(),
			animations);
	}

	private static Texture2D LoadTexture(string path)
	{
		Image image = Image.LoadFromFile(path) ?? throw new FileNotFoundException("Could not load frame.", path);
		image.GenerateMipmaps();
		return ImageTexture.CreateFromImage(image);
	}
}
