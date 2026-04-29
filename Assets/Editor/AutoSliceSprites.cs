using UnityEngine;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using System.Collections.Generic;
using System.IO;

public class AutoSliceSprites
{
    private static readonly string[] targetFolders = new[]
    {
        "Assets/Samurai/Demon Samurai 2D Pixel Art/Demon Samurai 2D Pixel Art/Demon Samurai 2D Pixel Art/Sprites",
        "Assets/Samurai/Samurai #6 2D Pixel Art v1.1/Samurai #6 2D Pixel Art v1.1/Samurai #6 2D Pixel Art v1.1/Sprites",
    };

    [MenuItem("Tools/Auto Slice Enemy Sprites")]
    public static void SliceAll()
    {
        var factory = new SpriteDataProviderFactories();
        factory.Init();

        int count = 0;
        foreach (var folder in targetFolders)
        {
            var guids = AssetDatabase.FindAssets("t:Texture2D", new[] { folder });
            foreach (var guid in guids)
            {
                var path     = AssetDatabase.GUIDToAssetPath(guid);
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null) continue;

                importer.spriteImportMode    = SpriteImportMode.Multiple;
                importer.spritePixelsPerUnit = 32f;
                importer.filterMode          = FilterMode.Point;
                importer.textureCompression  = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();

                var provider = factory.GetSpriteEditorDataProviderFromObject(importer);
                provider.InitSpriteEditorDataProvider();

                var texProvider = provider.GetDataProvider<ITextureDataProvider>();
                var tex = texProvider.GetReadableTexture2D();
                if (tex == null) { Debug.LogWarning($"texture null: {path}"); continue; }

                var rects = GetAutoSliceRects(tex, Path.GetFileNameWithoutExtension(path));
                provider.SetSpriteRects(rects);
                provider.Apply();
                importer.SaveAndReimport();

                count++;
                Debug.Log($"Sliced: {path} ({rects.Length} sprites)");
            }
        }

        AssetDatabase.Refresh();
        EditorUtility.DisplayDialog("完了", $"{count} 枚のスプライトをスライスしました！", "OK");
    }

    static SpriteRect[] GetAutoSliceRects(Texture2D tex, string baseName)
    {
        // アルファ値でスプライトの境界を検出（列ごとにスキャン）
        var pixels   = tex.GetPixels32();
        int width    = tex.width;
        int height   = tex.height;

        bool ColEmpty(int x)
        {
            for (int y = 0; y < height; y++)
                if (pixels[y * width + x].a > 10) return false;
            return true;
        }
        bool RowEmpty(int y)
        {
            for (int x = 0; x < width; x++)
                if (pixels[y * width + x].a > 10) return false;
            return true;
        }

        // キャラの最下行（足元）を検出
        int footRow = -1;
        for (int y = 0; y < height; y++)
        {
            if (!RowEmpty(y)) { footRow = y; break; }
        }
        if (footRow < 0) return new SpriteRect[0];

        // 足元の正規化Y（フルキャンバス内での位置）
        float pivotY = (float)footRow / height;

        // 列スキャンでフレーム境界を検出
        var boundaries = new List<(int start, int end)>();
        int inStart = -1;
        for (int x = 0; x <= width; x++)
        {
            bool empty = (x == width) || ColEmpty(x);
            if (!empty && inStart < 0) inStart = x;
            else if (empty && inStart >= 0) { boundaries.Add((inStart, x)); inStart = -1; }
        }
        if (boundaries.Count == 0) return new SpriteRect[0];

        int frameCount = boundaries.Count;
        int frameW     = width / frameCount;

        Debug.Log($"[{baseName}] frames={frameCount} footRow={footRow} pivotY={pivotY:F3}");

        // フルキャンバス rect + 足元ピボット
        var list = new List<SpriteRect>();
        for (int i = 0; i < frameCount; i++)
        {
            list.Add(new SpriteRect
            {
                name      = $"{baseName}_{i}",
                rect      = new Rect(i * frameW, 0, frameW, height),
                pivot     = new Vector2(0.5f, pivotY),
                alignment = SpriteAlignment.Custom,
            });
        }
        return list.ToArray();
    }
}
