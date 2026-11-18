using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Works out where the stickers go on every gun model the game has (StickerSearch: the default models and the skins'
/// own) and stores it in Assets/Resources/StickerPlaces.txt, so the game does not have to while it runs (StickerSpots
/// reads it). It runs before every build (DesertStrikeSetup), and from the menu. Between builds a changed model is no
/// worse off: the game notices it no longer matches and looks at it again itself.
/// </summary>
public static class StickerPlacesBuilder
{
    const string FilePath = "Assets/Resources/" + StickerSpots.TablePath + ".txt";

    [MenuItem("Low Strike/Rebuild Sticker Places")]
    public static void Build()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var text = new StringBuilder(StickerSpots.Header).Append('\n');
        int models = 0, short4 = 0;
        // The guns are built in a scene of their own, which goes with them.
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var holder = new GameObject("Sticker places");
            SceneManager.MoveGameObjectToScene(holder, scene);
            foreach (var (weapon, skin) in StickerSpots.OwnModels())
            {
                var shown = skin ?? WeaponSkins.DefaultFor(weapon);
                var root = WeaponModels.Build(weapon, holder.transform, false, out _, skin);
                string key = StickerSpots.ModelKey(weapon, shown);
                var places = StickerSearch.Find(StickerSpots.PartsOf(root), weapon.Slot == WeaponSlot.Primary, StickerSearch.RulesFor(key));
                text.Append(StickerSpots.Line(key, StickerSpots.Fingerprint(root), places)).Append('\n');
                models++;
                if (places.Count < StickerSearch.Slots)
                {
                    short4++;
                    Debug.LogWarning($"[Stickers] {weapon.Name} / {WeaponSkins.ModelPath(weapon, shown)}: only {places.Count} places for stickers");
                }
                Object.DestroyImmediate(root.gameObject);
            }
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
        }

        string content = text.ToString();
        if (File.Exists(FilePath) && File.ReadAllText(FilePath) == content) return;
        File.WriteAllText(FilePath, content);
        AssetDatabase.ImportAsset(FilePath);
        Debug.Log($"[Stickers] Sticker places stored for {models} gun models{(short4 > 0 ? $" ({short4} with fewer than 4)" : "")}, {clock.ElapsedMilliseconds} ms");
    }
}
