using UnityEditor;
using UnityEngine;

public class PixelArtTextureSetup
{
    // 対象フォルダ（ここにあるテクスチャをすべて修正）
    private static readonly string[] TargetFolders = new[]
    {
        "Assets/Samurai/Samurai #4 2D Pixel Art v1.1",
        "Assets/Samurai/Autumn Forest 2D Pixel Art",
        "Assets/Samurai/Samurai Panda 2D Pixel Art",
    };

    [MenuItem("Tools/Samurai/ピクセルアート テクスチャ修正（Point Filter）")]
    public static void FixAllTextures()
    {
        string[] guids = AssetDatabase.FindAssets("t:Texture2D", TargetFolders);
        int count = 0;

        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) continue;

            bool changed = false;

            // Point フィルター（ぼかしなし）
            if (importer.filterMode != FilterMode.Point)
            {
                importer.filterMode = FilterMode.Point;
                changed = true;
            }

            // 圧縮なし（ピクセルアートは圧縮で色が崩れる）
            if (importer.textureCompression != TextureImporterCompression.Uncompressed)
            {
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                changed = true;
            }

            // ミップマップ不要
            if (importer.mipmapEnabled)
            {
                importer.mipmapEnabled = false;
                changed = true;
            }

            if (changed)
            {
                importer.SaveAndReimport();
                count++;
                Debug.Log($"修正: {path}");
            }
        }

        Debug.Log($"✅ {count} 枚のテクスチャを Point Filter に変更しました。");
        EditorUtility.DisplayDialog(
            "テクスチャ修正完了",
            $"{count} 枚のテクスチャをピクセルアート設定（Point Filter・無圧縮）に変更しました。",
            "OK");
    }
}
