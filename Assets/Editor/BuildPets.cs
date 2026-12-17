using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using PowerTools;
using UnityEditor;
using UnityEngine;

public static class BuildPets
{
    private const string Root = "Assets/Eclipse/Pets";
    private const string ShadowPath = Root + "/PetShadow.png";
    private const int PetLayer = 8;

    private const float PrefabScale = 0.35f;
    private const float ColliderRadius = 0.1964f;
    private const float ColliderOffsetY = -0.5f;
    private const float ShadowScale = 1.4f;

    private static readonly (string Name, bool Required, float Fps)[] Clips =
    {
        ("Idle", true, 12f),
        ("Walk", true, 12f),
        ("Sad", false, 12f),
        ("Scared", false, 24f),
        ("Pet", false, 12f),
    };

    [MenuItem("Eclipse/Mascotas/Crear o actualizar prefabs")]
    public static void BuildAll()
    {
        if (!Directory.Exists(Root))
        {
            Debug.LogError("Mascotas: no existe la carpeta " + Root + ". Créala y pon dentro una subcarpeta por mascota.");
            return;
        }

        if (!File.Exists(ShadowPath))
        {
            Debug.LogError("Mascotas: falta " + ShadowPath + " (la sombra que va debajo de cada mascota).");
            return;
        }

        ConfigureImporter(ShadowPath);
        AssetDatabase.Refresh();
        var shadowSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ShadowPath);

        var pets = Directory.GetDirectories(Root).Select(d => Path.GetFileName(d)).OrderBy(n => n).ToArray();
        if (pets.Length == 0)
        {
            Debug.LogError("Mascotas: no hay ninguna subcarpeta en " + Root + " (por ejemplo " + Root + "/EclipseTestPet).");
            return;
        }

        var built = pets.Count(pet => BuildPet(pet, shadowSprite));
        AssetDatabase.SaveAssets();
        Debug.Log("Mascotas: " + built + " de " + pets.Length + " prefab(s) listos. Ahora reconstruye el bundle (Eclipse > Build asset bundles).");
    }

    private static bool BuildPet(string pet, Sprite shadowSprite)
    {
        var folder = Root + "/" + pet;

        var files = Clips.ToDictionary(c => c.Name, c => FindFrames(folder, c.Name));
        foreach (var clip in Clips.Where(c => files[c.Name].Length == 0))
        {
            if (clip.Required)
            {
                Debug.LogError("Mascota [" + pet + "]: faltan los dibujos de " + clip.Name + " (" + clip.Name + "_00.png, " + clip.Name + "_01.png...). Es obligatoria: no se crea el prefab.");
                return false;
            }

            Debug.LogWarning("Mascota [" + pet + "]: no hay dibujos de " + clip.Name + ". Se queda sin esa animación.");
        }

        var present = Clips.Where(c => files[c.Name].Length > 0).ToArray();

        foreach (var path in present.SelectMany(c => files[c.Name]))
        {
            ConfigureImporter(path);
        }

        AssetDatabase.Refresh();

        var sprites = new Dictionary<string, Sprite[]>();
        Vector2? size = null;
        foreach (var clip in present)
        {
            var loaded = files[clip.Name].Select(p => AssetDatabase.LoadAssetAtPath<Sprite>(p)).ToArray();
            if (loaded.Any(s => s == null))
            {
                Debug.LogError("Mascota [" + pet + "]: algún dibujo de " + clip.Name + " no se pudo cargar como Sprite. Revisa su Inspector (Texture Type = Sprite).");
                return false;
            }

            foreach (var sprite in loaded)
            {
                var current = new Vector2(sprite.rect.width, sprite.rect.height);
                size ??= current;
                if (current != size.Value)
                {
                    Debug.LogError("Mascota [" + pet + "]: '" + sprite.name + "' mide " + current.x + "x" + current.y + " px y los demás " + size.Value.x + "x" + size.Value.y
                                   + ". Todos los dibujos de una mascota deben tener el mismo lienzo. No se creó el prefab.");
                    return false;
                }
            }

            sprites[clip.Name] = loaded;
        }

        var clips = new Dictionary<string, AnimationClip>();
        foreach (var clip in present)
        {
            clips[clip.Name] = CreateOrUpdateClip(folder, pet + "-" + clip.Name, sprites[clip.Name], clip.Fps);
        }

        BuildPrefab(folder, pet, clips, sprites["Idle"][0], shadowSprite, size.Value);
        Debug.Log("Mascota [" + pet + "]: prefab " + pet + ".prefab con " + present.Length + " animación(es), lienzo " + size.Value.x + "x" + size.Value.y + ".");
        return true;
    }

    private static void BuildPrefab(string folder, string pet, Dictionary<string, AnimationClip> clips, Sprite firstIdle, Sprite shadowSprite, Vector2 canvas)
    {
        var path = folder + "/" + pet + ".prefab";
        var isNew = !File.Exists(path);

        var root = isNew ? new GameObject(pet) : PrefabUtility.LoadPrefabContents(path);
        if (isNew)
        {
            root.transform.localScale = Vector3.one * PrefabScale;
        }

        root.layer = PetLayer;

        var renderer = GetOrAdd<SpriteRenderer>(root);
        renderer.sprite = firstIdle;

        var animator = GetOrAdd<Animator>(root);
        animator.runtimeAnimatorController = null;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animator.updateMode = AnimatorUpdateMode.Normal;

        var spriteAnim = GetOrAdd<SpriteAnim>(root);
        spriteAnim.m_defaultAnim = clips["Idle"];

        var collider = GetOrAdd<CircleCollider2D>(root);
        var body = GetOrAdd<Rigidbody2D>(root);
        if (isNew)
        {
            collider.radius = ColliderRadius;
            collider.offset = new Vector2(0f, ColliderOffsetY);
            body.gravityScale = 0f;
            body.constraints = RigidbodyConstraints2D.FreezeRotation;
            body.interpolation = RigidbodyInterpolation2D.Interpolate;
        }

        var halfHeight = canvas.y / 200f;

        var shadow = GetOrAddChild(root, "Shadow", new Vector3(0f, -0.85f * halfHeight, 0.1f), ShadowScale, out _);
        var shadowRenderer = GetOrAdd<SpriteRenderer>(shadow);
        shadowRenderer.sprite = shadowSprite;

        var hand = GetOrAddChild(root, "HandPos", new Vector3(0f, 1.2f * halfHeight, -0.1f), 1f, out var handIsNew);
        if (handIsNew)
        {
            hand.SetActive(false);
        }

        // El componente del juego, con todo conectado.
        var petBehaviour = GetOrAdd<PetBehaviour>(root);
        petBehaviour.animator = spriteAnim;
        petBehaviour.rigidbody = body;
        petBehaviour.collider = collider;
        petBehaviour.pettingHandPosition = hand.transform;
        petBehaviour.idleClip = clips["Idle"];
        petBehaviour.walkClip = clips["Walk"];
        petBehaviour.sadClip = clips.GetValueOrDefault("Sad");
        petBehaviour.scaredClip = clips.GetValueOrDefault("Scared");
        petBehaviour.petClip = clips.GetValueOrDefault("Pet");
        petBehaviour.renderers = new[] { renderer };
        petBehaviour.shadows = new[] { shadowRenderer };

        PrefabUtility.SaveAsPrefabAsset(root, path);
        if (isNew)
        {
            Object.DestroyImmediate(root);
        }
        else
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static GameObject GetOrAddChild(GameObject parent, string name, Vector3 position, float scale, out bool created)
    {
        var existing = parent.transform.Find(name);
        created = existing == null;
        if (!created)
        {
            existing.gameObject.layer = PetLayer;
            return existing.gameObject;
        }

        var child = new GameObject(name) { layer = PetLayer };
        child.transform.SetParent(parent.transform, false);
        child.transform.localPosition = position;
        child.transform.localScale = Vector3.one * scale;
        return child;
    }

    private static T GetOrAdd<T>(GameObject target)
        where T : Component
    {
        var component = target.GetComponent<T>();
        return component != null ? component : target.AddComponent<T>();
    }

    private static string[] FindFrames(string folder, string clip)
    {
        var pattern = new Regex("^" + Regex.Escape(clip) + @"_(\d+)\.png$");
        return Directory.GetFiles(folder, clip + "_*.png")
            .Select(f => f.Replace('\\', '/'))
            .Select(f => (Path: f, Match: pattern.Match(Path.GetFileName(f))))
            .Where(x => x.Match.Success)
            .OrderBy(x => int.Parse(x.Match.Groups[1].Value))
            .Select(x => x.Path)
            .ToArray();
    }

    private static AnimationClip CreateOrUpdateClip(string folder, string clipName, Sprite[] frames, float fps)
    {
        var clip = new AnimationClip { frameRate = fps };
        var binding = new EditorCurveBinding { type = typeof(SpriteRenderer), path = string.Empty, propertyName = "m_Sprite" };

        var keys = new ObjectReferenceKeyframe[frames.Length + 1];
        for (var i = 0; i < frames.Length; i++)
        {
            keys[i] = new ObjectReferenceKeyframe { time = i / fps, value = frames[i] };
        }

        keys[frames.Length] = new ObjectReferenceKeyframe { time = frames.Length / fps, value = frames[frames.Length - 1] };
        AnimationUtility.SetObjectReferenceCurve(clip, binding, keys);

        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = true;
        AnimationUtility.SetAnimationClipSettings(clip, settings);

        var path = folder + "/" + clipName + ".anim";
        var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (existing == null)
        {
            AssetDatabase.CreateAsset(clip, path);
            existing = clip;
        }
        else
        {
            EditorUtility.CopySerialized(clip, existing);
            existing.name = clipName;
            EditorUtility.SetDirty(existing);
        }

        Debug.Log("Clip " + clipName + ": " + frames.Length + " fotogramas a " + fps + " fps (" + (frames.Length / fps).ToString("0.00") + " s por vuelta).");
        return existing;
    }

    private static void ConfigureImporter(string path)
    {
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = 100f;
        importer.mipmapEnabled = false;
        importer.alphaIsTransparency = true;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.maxTextureSize = 2048;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.filterMode = FilterMode.Bilinear;

        var settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        settings.spriteAlignment = (int)SpriteAlignment.Center;
        settings.spriteMeshType = SpriteMeshType.FullRect;
        importer.SetTextureSettings(settings);

        importer.SaveAndReimport();
    }
}