using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Writes Assets/Resources/Skins/index.json from the skin folders (Skins/&lt;weapon name&gt;/&lt;skin name&gt;/) and the
/// default model folders (Models/&lt;weapon name&gt;/model.fbx), so the game knows what exists, and packs each skin to
/// send to games that do not have it (SkinPackBuilder). It runs by itself whenever something in those folders
/// changes, and before every build. It also keeps the gun models readable for the stickers (KeepModelsReadable) and
/// the parts' names in models of a single part (KeepPartNames).
/// </summary>
public class SkinIndexBuilder : AssetPostprocessor
{
    const string SkinsFolder = "Assets/Resources/Skins";
    const string ModelsFolder = "Assets/Resources/Models";
    const string IndexPath = SkinsFolder + "/index.json";

    [MenuItem("Low Strike/Rebuild Skin Index")]
    public static void Build()
    {
        KeepModelsReadable();
        KeepPartNames();
        var index = MakeIndex();
        SkinPackBuilder.Build(index);

        string text = JsonUtility.ToJson(index, true);
        if (File.Exists(IndexPath) && File.ReadAllText(IndexPath) == text) return;
        File.WriteAllText(IndexPath, text);
        AssetDatabase.ImportAsset(IndexPath);
        Debug.Log($"[Skins] Skin index updated: {index.skins.Count} skins, {index.models.Count} default models.");
    }

    public static SkinIndex MakeIndex()
    {
        var index = new SkinIndex();
        if (Directory.Exists(ModelsFolder))
        {
            foreach (var modelDir in Directory.GetDirectories(ModelsFolder).OrderBy(d => d))
            {
                string weaponFolder = Path.GetFileName(modelDir);
                var weapon = WeaponData.Find(weaponFolder);
                if (weapon == null)
                {
                    Debug.LogWarning($"[Skins] Models folder '{weaponFolder}' is not a weapon name; skipping it.");
                    continue;
                }
                if (HasFile(modelDir, "model", ".fbx", ".obj"))
                    index.models.Add(new ModelIndexEntry { weapon = weapon.Id, path = $"Models/{weaponFolder}/model" });
            }
        }
        if (Directory.Exists(SkinsFolder))
        {
            foreach (var weaponDir in Directory.GetDirectories(SkinsFolder).OrderBy(d => d))
            {
                string weaponFolder = Path.GetFileName(weaponDir);
                var weapon = WeaponData.Find(weaponFolder);
                if (weapon == null)
                {
                    Debug.LogWarning($"[Skins] Folder '{weaponFolder}' is not a weapon name (e.g. 'AK-47', 'Glock-18', 'Knife'); skipping it.");
                    continue;
                }

                // "Default" first (it is the weapon's default skin), then alphabetical.
                var skinDirs = Directory.GetDirectories(weaponDir)
                    .OrderBy(d => Path.GetFileName(d) == "Default" ? "" : Path.GetFileName(d));
                foreach (var skinDir in skinDirs)
                {
                    string id = Path.GetFileName(skinDir);
                    var info = new SkinInfo();
                    string json = Path.Combine(skinDir, "skin.json");
                    if (File.Exists(json)) JsonUtility.FromJsonOverwrite(File.ReadAllText(json), info);
                    if (string.IsNullOrEmpty(info.name)) info.name = id;

                    index.skins.Add(new SkinIndexEntry
                    {
                        weapon = weapon.Id,
                        id = id,
                        folder = $"Skins/{weaponFolder}/{id}",
                        hasModel = HasFile(skinDir, "model", ".fbx", ".obj"),
                        hasMain = HasFile(skinDir, "main", ".png", ".jpg", ".jpeg"),
                        hasGrip = HasFile(skinDir, "grip", ".png", ".jpg", ".jpeg"),
                        hasDetail = HasFile(skinDir, "detail", ".png", ".jpg", ".jpeg"),
                        hasProjectile = HasFile(skinDir, "projectile", ".fbx", ".obj"),
                        info = info,
                    });
                }
            }
        }
        return index;
    }

    // Stickers (StickerSpots) read the guns' triangles while the game runs, in builds too, so the gun models (Models/
    // and skins' own; not the knives', which have no stickers) keep Read/Write on. Only these few models reimport.
    static void KeepModelsReadable()
    {
        foreach (string folder in new[] { ModelsFolder, SkinsFolder })
        {
            if (!Directory.Exists(folder)) continue;
            foreach (string file in Directory.GetFiles(folder, "model.*", SearchOption.AllDirectories))
            {
                string path = file.Replace(Path.DirectorySeparatorChar, '/');
                if (!path.EndsWith("/model.fbx") && !path.EndsWith("/model.obj")) continue;
                var weapon = WeaponData.Find(path.Substring(folder.Length + 1).Split('/')[0]);   // Models/<weapon>/, Skins/<weapon>/
                if (!WeaponStickers.Allowed(weapon)) continue;
                if (!(AssetImporter.GetAtPath(path) is ModelImporter importer) || importer.isReadable) continue;
                importer.isReadable = true;
                importer.SaveAndReimport();
                Debug.Log($"[Stickers] Read/Write on for {path} (stickers read its triangles)");
            }
        }
    }

    // Unity makes the only object of a model file the model itself and names it after the file. parts.json knows it by its
    // own name, so the game would not find its look (the Birthday RPG's bitcoin came out in plain dark metal). With
    // "preserve hierarchy" it stays a part of the model, under its own name, like the parts of all the others.
    static void KeepPartNames()
    {
        foreach (string folder in new[] { ModelsFolder, SkinsFolder })
        {
            if (!Directory.Exists(folder)) continue;
            foreach (string file in Directory.GetFiles(folder, "*.fbx", SearchOption.AllDirectories))
            {
                string path = file.Replace(Path.DirectorySeparatorChar, '/');
                if (!(AssetImporter.GetAtPath(path) is ModelImporter importer) || importer.preserveHierarchy) continue;
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (model == null || !model.TryGetComponent<MeshFilter>(out _)) continue;   // its parts are children: named
                importer.preserveHierarchy = true;
                importer.SaveAndReimport();
                Debug.Log($"[Skins] {path} has a single part: its own name is kept");
            }
        }
    }

    static bool HasFile(string folder, string name, params string[] extensions) =>
        extensions.Any(extension => File.Exists(Path.Combine(folder, name + extension)));

    static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
    {
        bool skinsChanged = imported.Concat(deleted).Concat(moved).Concat(movedFrom)
            .Any(path => (path.StartsWith(SkinsFolder + "/") || path.StartsWith(ModelsFolder + "/")) && path != IndexPath);
        if (skinsChanged) EditorApplication.delayCall += Build;
    }
}
