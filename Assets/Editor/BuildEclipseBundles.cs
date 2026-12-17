// Script de editor que construye los assetbundles de Eclipse. NO forma parte del mod: solo se ejecuta dentro del Editor de Unity.
// Todo lo que haya bajo Assets/Eclipse entra en el bundle "eclipse-assets" automáticamente.
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class BuildEclipseBundles
{
    private const string BundleName = "eclipse-assets";
    private const string SourceFolder = "Assets/Eclipse";
    private const string OutputFolder = "Build";

    [MenuItem("Eclipse/Build asset bundles (Windows + Android)")]
    public static void BuildAll()
    {
        // El build reimporta los assets para cada plataforma; con un inspector de textura abierto da error
        // "Could not find the requested Platform Texture Settings". Por eso se deselecciona todo antes.
        Selection.activeObject = null;

        // Antes de construir, comprobamos QUE HAY algo que empaquetar. Si la lista está vacía, Unity solo dice
        // "No AssetBundle has been set for this build", que no ayuda; aquí explicamos qué revisar.
        var assets = FindBundleAssets();
        if (assets.Length == 0)
        {
            Debug.LogError("Eclipse: no se encontró NINGÚN asset en '" + SourceFolder + "'. Revisa que tu PNG esté dentro de esa carpeta "
                           + "(p. ej. Assets/Eclipse/Sprites/Banner.png), que se vea en la ventana Project y pulsa Assets > Refresh (Ctrl+R).");
            return;
        }

        // Muestra en la consola exactamente qué va a entrar en el bundle.
        Debug.Log("Eclipse: " + assets.Length + " asset(s) para el bundle:\n" + string.Join("\n", assets));

        AssignBundleName(assets);
        Build(BuildTarget.StandaloneWindows64, "win", assets);
        Build(BuildTarget.Android, "android", assets);
        Debug.Log("Eclipse: bundles listos en la carpeta Build, junto a Assets.");
    }

    // Línea de comandos: Unity -batchmode -quit -projectPath . -executeMethod BuildEclipseBundles.BuildAllCli
    public static void BuildAllCli()
    {
        BuildAll();
    }

    // Lista los archivos que entran en el bundle: todo lo que cuelga de Assets/Eclipse excepto carpetas y scripts.
    // Se usa GetAllAssetPaths (la lista completa que conoce Unity) y se filtra por ruta: es más fiable que FindAssets("").
    private static string[] FindBundleAssets()
    {
        return AssetDatabase.GetAllAssetPaths()
            .Where(path => path.StartsWith(SourceFolder + "/")
                           && !AssetDatabase.IsValidFolder(path)
                           && !path.EndsWith(".cs"))
            .Distinct()
            .ToArray();
    }

    // Pone el nombre de bundle a cada asset para que no haya que hacerlo a mano en el Inspector.
    private static void AssignBundleName(string[] assets)
    {
        foreach (var path in assets)
        {
            var importer = AssetImporter.GetAtPath(path);
            if (importer != null && importer.assetBundleName != BundleName)
            {
                importer.SetAssetBundleNameAndVariant(BundleName, "");
            }
        }

        AssetDatabase.SaveAssets();
    }

    private static void Build(BuildTarget target, string suffix, string[] assets)
    {
        var temp = Path.Combine(OutputFolder, "tmp-" + suffix);
        Directory.CreateDirectory(temp);

        // Los assets se listan explícitamente (no se dejan a los nombres de bundle de los importadores),
        // así el bundle siempre incluye su objeto AssetBundle con los nombres de los assets.
        var build = new[] { new AssetBundleBuild { assetBundleName = BundleName, assetNames = assets } };

        // ChunkBasedCompression (LZ4): el juego puede leer partes del bundle sin descomprimirlo entero.
        var manifest = BuildPipeline.BuildAssetBundles(temp, build, BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.ForceRebuildAssetBundle, target);
        if (manifest == null)
        {
            throw new System.Exception("BuildAssetBundles falló para " + target + "; mira los errores anteriores en la consola. Si es Android, comprueba que el módulo Android Build Support está instalado.");
        }

        var built = Path.Combine(temp, BundleName);
        var final = Path.Combine(OutputFolder, BundleName + "-" + suffix + ".bundle");
        if (File.Exists(final))
        {
            File.Delete(final);
        }

        File.Move(built, final);
        Directory.Delete(temp, true);
        Debug.Log("Generado " + final + " con " + assets.Length + " asset(s).");
    }
}