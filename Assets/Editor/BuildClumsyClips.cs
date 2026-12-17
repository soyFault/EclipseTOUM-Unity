// Script de editor (solo corre dentro de Unity; NO es parte del mod).
// Crea los clips de Clumsy con un solo clic a partir de tus dibujos.
//
// Estructura de carpetas (una subcarpeta por TIPO DE CUERPO):
//   Assets/Eclipse/Animations/Clumsy/Normal/ClumsyFall1_00.png, ClumsyFall1_01.png, ...
//   Assets/Eclipse/Animations/Clumsy/Horse/ ...   (cuando existan)
//
// Cada clip es UNA animación completa (caída + levantarse, o caída + muerte), dibujada por ti.
// Los PNG se llaman  <Clip>_<NN>.png  y se reproducen por orden numérico (00, 01 ... 10, 11 ...).
// Clips:  ClumsyFall1, ClumsyFall2, ClumsyFallDeath1, ClumsyFallDeath2
//
// El .anim se guarda en la MISMA carpeta que sus dibujos. Nombre del clip:
//   - cuerpo "Normal":  ClumsyFall1            (el que busca el mod)
//   - otros cuerpos:    ClumsyFall1-Horse ...  (los nombres deben ser únicos dentro del bundle)
//
// Si de algún clip no hay dibujos, se avisa y se salta. Dentro de una carpeta de cuerpo, todos los
// fotogramas deben tener el mismo tamaño y el pivote del juego en el CENTRO del lienzo (se comprueba).
//
// Menú:  Eclipse > Clumsy > Crear clips de caída
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

public static class BuildClumsyClips
{
    private const string Root = "Assets/Eclipse/Animations/Clumsy";

    // El cuerpo cuyos clips no llevan sufijo (son los que carga el mod por defecto).
    private const string DefaultBody = "Normal";

    // Fotogramas por segundo de los clips. Súbelo para animaciones más rápidas, bájalo para más lentas.
    private const float FramesPerSecond = 12f;

    // Los clips que se crean. El nombre del clip es también el prefijo de sus PNG.
    private static readonly string[] Clips = { "ClumsyFall1", "ClumsyFall2", "ClumsyFallDeath1", "ClumsyFallDeath2" };

    [MenuItem("Eclipse/Clumsy/Crear clips de caída")]
    public static void Build()
    {
        if (!Directory.Exists(Root))
        {
            Debug.LogError("No existe la carpeta " + Root);
            return;
        }

        // Una subcarpeta por tipo de cuerpo (Normal, Horse...).
        var bodies = Directory.GetDirectories(Root).Select(d => Path.GetFileName(d)).OrderBy(n => n).ToArray();
        if (bodies.Length == 0)
        {
            Debug.LogError("Clumsy: no hay subcarpetas de cuerpo en " + Root + " (se espera, por ejemplo, " + Root + "/" + DefaultBody + ").");
            return;
        }

        var created = 0;
        foreach (var body in bodies)
        {
            created += BuildBody(body);
        }

        AssetDatabase.SaveAssets();
        Debug.Log("Clumsy: " + created + " clip(s) creados en total. Ahora reconstruye el bundle (Eclipse > Build asset bundles).");
    }

    // Crea los clips de un tipo de cuerpo. Devuelve cuántos creó.
    private static int BuildBody(string body)
    {
        var folder = Root + "/" + body;

        // 1) Localizar los PNG de cada clip (ordenados por el número del final).
        var files = new Dictionary<string, string[]>();
        foreach (var clip in Clips)
        {
            files[clip] = FindFrames(folder, clip);
        }

        var present = Clips.Where(c => files[c].Length > 0).ToArray();
        foreach (var clip in Clips.Where(c => files[c].Length == 0))
        {
            Debug.LogWarning("Clumsy [" + body + "]: no hay dibujos de " + clip + " (se esperan " + clip + "_00.png, " + clip + "_01.png...). Se salta ese clip.");
        }

        if (present.Length == 0)
        {
            return 0;
        }

        // 2) Dejar cada PNG como Sprite con los ajustes correctos.
        foreach (var path in present.SelectMany(c => files[c]))
        {
            ConfigureImporter(path);
        }

        AssetDatabase.Refresh();

        // 3) Cargar los sprites y comprobar que todos miden lo mismo.
        var sprites = new Dictionary<string, Sprite[]>();
        Vector2? size = null;
        foreach (var clip in present)
        {
            var loaded = files[clip].Select(p => AssetDatabase.LoadAssetAtPath<Sprite>(p)).ToArray();
            if (loaded.Any(s => s == null))
            {
                Debug.LogError("Clumsy [" + body + "]: algún dibujo de " + clip + " no se pudo cargar como Sprite. Revisa su Inspector (Texture Type = Sprite).");
                return 0;
            }

            foreach (var sprite in loaded)
            {
                var current = new Vector2(sprite.rect.width, sprite.rect.height);
                size ??= current;
                if (current != size.Value)
                {
                    Debug.LogError("Clumsy [" + body + "]: '" + sprite.name + "' mide " + current.x + "x" + current.y + " px y los demás " + size.Value.x + "x" + size.Value.y
                                   + ". Todos los fotogramas de un cuerpo deben tener el mismo lienzo, o el personaje saltará de sitio. No se creó ningún clip de " + body + ".");
                    return 0;
                }
            }

            sprites[clip] = loaded;
        }

        // 4) Crear cada clip, en la carpeta de su cuerpo.
        foreach (var clip in present)
        {
            var assetName = body == DefaultBody ? clip : clip + "-" + body;
            CreateClip(folder, assetName, sprites[clip]);
        }

        Debug.Log("Clumsy [" + body + "]: " + present.Length + " clip(s), " + FramesPerSecond + " fps, lienzo " + size.Value.x + "x" + size.Value.y + ".");
        return present.Length;
    }

    // Busca <clip>_<número>.png (y solo eso: así "ClumsyFall1" no se confunde con otros nombres) y ordena por el número.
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

    // Crea (o reemplaza) un clip que va cambiando el sprite del SpriteRenderer fotograma a fotograma.
    private static void CreateClip(string folder, string clipName, Sprite[] frames)
    {
        var clip = new AnimationClip { frameRate = FramesPerSecond };
        var binding = new EditorCurveBinding { type = typeof(SpriteRenderer), path = string.Empty, propertyName = "m_Sprite" };

        // Un fotograma por cada sprite + uno final que repite el último, para que el clip dure exactamente N fotogramas.
        var keys = new ObjectReferenceKeyframe[frames.Length + 1];
        for (var i = 0; i < frames.Length; i++)
        {
            keys[i] = new ObjectReferenceKeyframe { time = i / FramesPerSecond, value = frames[i] };
        }

        keys[frames.Length] = new ObjectReferenceKeyframe { time = frames.Length / FramesPerSecond, value = frames[frames.Length - 1] };
        AnimationUtility.SetObjectReferenceCurve(clip, binding, keys);

        // Sin bucle: se reproduce una vez (si fuera en bucle, el juego esperaría para siempre a que terminara).
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = false;
        AnimationUtility.SetAnimationClipSettings(clip, settings);

        var path = folder + "/" + clipName + ".anim";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(clip, path);
        Debug.Log("Clip " + clipName + ": " + frames.Length + " fotogramas, " + (frames.Length / FramesPerSecond).ToString("0.00") + " s.");
    }

    // Ajustes de importación: Sprite, 100 píxeles por unidad, pivote en el CENTRO, sin compresión ni reescalado.
    private static void ConfigureImporter(string path)
    {
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = 100f;
        importer.mipmapEnabled = false;
        importer.alphaIsTransparency = true;
        importer.npotScale = TextureImporterNPOTScale.None; // 384 x 320 no es potencia de 2: que Unity NO lo reescale
        importer.maxTextureSize = 2048;                     // por encima del tamaño de tus dibujos: que Unity NO los reduzca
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