using UnityEngine;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using System.Collections.Generic;
using System.IO;

/// <summary>
/// Step1: PPU=100 + 足元ピボット設定
/// Step2: アニメクリップ + OverrideController 生成
/// </summary>
public class FixNewEnemySprites
{
    static readonly string DS = "Assets/Samurai/Demon Samurai 2D Pixel Art/Demon Samurai 2D Pixel Art/Demon Samurai 2D Pixel Art/Sprites";
    static readonly string S6 = "Assets/Samurai/Samurai #6 2D Pixel Art v1.1/Samurai #6 2D Pixel Art v1.1/Samurai #6 2D Pixel Art v1.1/Sprites";
    static readonly string PANDA = "Assets/Animations/Enemy/PandaController.controller";
    static readonly string OUT_DS = "Assets/Animations/DemonSamurai";
    static readonly string OUT_S6 = "Assets/Animations/Samurai6";

    static readonly (string png, string origClip, bool loop)[] Map =
    {
        ("IDLE",     "E_Idle",    true),
        ("RUN",      "E_Run",     true),
        ("ATTACK 1", "E_Attack1", false),
        ("ATTACK 2", "E_Attack2", false),
        ("ATTACK 3", "E_Attack3", false),
        ("HURT",     "E_Hurt",    false),
        ("DEATH",    "E_Death",   false),
        ("DEFEND",   "E_Guard",   true),
    };

    // ===== Step 1: PPU と ピボット だけ修正 =====
    [MenuItem("Tools/Step1 Fix Sprite PPU and Pivot")]
    static void Step1()
    {
        FixFolder(DS);
        FixFolder(S6);
        AssetDatabase.Refresh();
        EditorUtility.DisplayDialog("Step1 完了", "PPU=100 + 足元ピボット設定完了\n次に Step2 を実行してください", "OK");
    }

    static void FixFolder(string folder)
    {
        var factory = new SpriteDataProviderFactories();
        factory.Init();

        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var imp  = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) continue;

            imp.spriteImportMode    = SpriteImportMode.Multiple;
            imp.spritePixelsPerUnit = 100f;
            imp.filterMode          = FilterMode.Point;
            imp.textureCompression  = TextureImporterCompression.Uncompressed;
            imp.SaveAndReimport();

            var prov = factory.GetSpriteEditorDataProviderFromObject(imp);
            prov.InitSpriteEditorDataProvider();
            var texProv = prov.GetDataProvider<ITextureDataProvider>();
            var tex = texProv.GetReadableTexture2D();
            if (tex == null) continue;

            // パンダと同様にタイトスライス + ピボット(0,0)
            var rects = TightSlice(tex, Path.GetFileNameWithoutExtension(path));
            if (rects.Length == 0) continue;

            prov.SetSpriteRects(rects);
            prov.Apply();
            imp.SaveAndReimport();
            Debug.Log($"Fixed: {Path.GetFileName(path)} → {rects.Length}フレーム, rect0={rects[0].rect}");
        }
    }

    // パンダ方式：フレームごとにタイトな矩形を検出、ピボット(0,0)=左下
    static SpriteRect[] TightSlice(Texture2D tex, string baseName)
    {
        var pixels = tex.GetPixels32();
        int w = tex.width, h = tex.height;

        bool ColEmpty(int x) { for (int y=0;y<h;y++) if(pixels[y*w+x].a>10) return false; return true; }

        // 列スキャンでフレーム境界を検出
        var frames = new List<(int x0, int x1)>();
        int start = -1;
        for (int x = 0; x <= w; x++)
        {
            bool empty = (x == w) || ColEmpty(x);
            if (!empty && start < 0) start = x;
            else if (empty && start >= 0) { frames.Add((start, x-1)); start = -1; }
        }
        if (frames.Count == 0) return new SpriteRect[0];

        var result = new List<SpriteRect>();
        for (int fi = 0; fi < frames.Count; fi++)
        {
            var (x0, x1) = frames[fi];
            // このフレーム内のY範囲を検出
            int yMin = h, yMax = -1;
            for (int y = 0; y < h; y++)
                for (int x = x0; x <= x1; x++)
                    if (pixels[y*w+x].a > 10) { if(y<yMin)yMin=y; if(y>yMax)yMax=y; }

            if (yMax < 0) continue;

            result.Add(new SpriteRect
            {
                name      = $"{baseName}_{fi}",
                rect      = new Rect(x0, yMin, x1-x0+1, yMax-yMin+1),
                pivot     = new Vector2(0f, 0f),   // パンダと同じ左下ピボット
                alignment = SpriteAlignment.BottomLeft,
            });
        }
        return result.ToArray();
    }

    // ===== Step 2: AnimClip + OverrideController 生成 =====
    [MenuItem("Tools/Step2 Generate Override Controllers")]
    static void Step2()
    {
        var baseCtrl = AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>(PANDA);
        if (baseCtrl == null) { Debug.LogError("PandaController が見つかりません"); return; }

        EnsureFolder(OUT_DS);
        EnsureFolder(OUT_S6);

        var dsClips = MakeClips(DS, OUT_DS, "DS");
        var s6Clips = MakeClips(S6, OUT_S6, "S6");

        MakeOverride(baseCtrl, dsClips, OUT_DS + "/DemonSamuraiCtrl.overrideController");
        MakeOverride(baseCtrl, s6Clips, OUT_S6 + "/Samurai6Ctrl.overrideController");

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorUtility.DisplayDialog("Step2 完了",
            "コントローラー生成完了！\n\n" +
            "enamey_1 Animator → Samurai6Ctrl\n" +
            "enamey_2 Animator → DemonSamuraiCtrl\n\nをドラッグしてください。", "OK");
    }

    static Dictionary<string, AnimationClip> MakeClips(string folder, string outDir, string prefix)
    {
        var result = new Dictionary<string, AnimationClip>();
        foreach (var (png, clipName, loop) in Map)
        {
            var path = folder + "/" + png + ".png";
            var sprites = new List<Sprite>();
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
                if (o is Sprite s) sprites.Add(s);
            if (sprites.Count == 0) { Debug.LogWarning($"スプライトなし: {path}"); continue; }

            sprites.Sort((a, b) => ExtractIdx(a.name).CompareTo(ExtractIdx(b.name)));

            var clip = new AnimationClip { frameRate = 12f };
            var setting = AnimationUtility.GetAnimationClipSettings(clip);
            setting.loopTime = loop;
            AnimationUtility.SetAnimationClipSettings(clip, setting);

            var keys = new ObjectReferenceKeyframe[sprites.Count];
            for (int i = 0; i < sprites.Count; i++)
                keys[i] = new ObjectReferenceKeyframe { time = i / 12f, value = sprites[i] };
            AnimationUtility.SetObjectReferenceCurve(clip,
                EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite"), keys);

            var dest = $"{outDir}/{prefix}_{clipName}.anim";
            AssetDatabase.DeleteAsset(dest);
            AssetDatabase.CreateAsset(clip, dest);
            result[clipName] = clip;
        }
        return result;
    }

    static void MakeOverride(UnityEditor.Animations.AnimatorController baseCtrl,
        Dictionary<string, AnimationClip> clips, string path)
    {
        var oc = new AnimatorOverrideController(baseCtrl);
        var list = new List<KeyValuePair<AnimationClip, AnimationClip>>();
        oc.GetOverrides(list);
        for (int i = 0; i < list.Count; i++)
            if (list[i].Key != null && clips.TryGetValue(list[i].Key.name, out var nc))
                list[i] = new KeyValuePair<AnimationClip, AnimationClip>(list[i].Key, nc);
        oc.ApplyOverrides(list);
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(oc, path);
    }

    static int ExtractIdx(string name)
    {
        int i = name.LastIndexOf('_');
        return i >= 0 && int.TryParse(name.Substring(i + 1), out int n) ? n : 0;
    }

    static void EnsureFolder(string path)
    {
        var parts = path.Split('/');
        var cur = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            var next = cur + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]);
            cur = next;
        }
    }
}
