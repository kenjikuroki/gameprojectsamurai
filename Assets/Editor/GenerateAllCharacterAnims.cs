using UnityEngine;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.U2D.Sprites;
using System.Collections.Generic;
using System.IO;

/// <summary>
/// Tools/Generate All Character Anims
/// 全7キャラのスプライトスライス + AnimClip + OverrideController を一括生成。
/// 実行前に Animator ウィンドウを閉じてください。
/// </summary>
public class GenerateAllCharacterAnims
{
    const string PANDA_CTRL = "Assets/Animations/SamuraiPanda/PandaController.controller";

    struct ClipMap
    {
        public string png;
        public string clipName;
        public bool   loop;
    }

    struct CharConfig
    {
        public string    animFolder;
        public string    spriteFolder;
        public string    ctrlName;
        public ClipMap[] maps;
    }

    static readonly ClipMap[] StandardMaps =
    {
        new ClipMap { png = "IDLE",     clipName = "E_Idle",    loop = true  },
        new ClipMap { png = "RUN",      clipName = "E_Run",     loop = true  },
        new ClipMap { png = "ATTACK 1", clipName = "E_Attack1", loop = false },
        new ClipMap { png = "ATTACK 2", clipName = "E_Attack2", loop = false },
        new ClipMap { png = "ATTACK 3", clipName = "E_Attack3", loop = false },
        new ClipMap { png = "HURT",     clipName = "E_Hurt",    loop = false },
        new ClipMap { png = "DEATH",    clipName = "E_Death",   loop = false },
        new ClipMap { png = "DEFEND",   clipName = "E_Guard",   loop = true  },
    };

    static CharConfig[] GetConfigs() => new CharConfig[]
    {
        new CharConfig
        {
            animFolder   = "Assets/Animations/Samurai2",
            spriteFolder = "Assets/Samurai/Samurai #2 2D Pixel Art/Samurai #2 2D Pixel Art/Sprites",
            ctrlName     = "Samurai2Ctrl.overrideController",
            maps = new ClipMap[]
            {
                new ClipMap { png = "IDLE",    clipName = "E_Idle",    loop = true  },
                new ClipMap { png = "RUN",     clipName = "E_Run",     loop = true  },
                new ClipMap { png = "ATTACK1", clipName = "E_Attack1", loop = false },
                new ClipMap { png = "ATTACK2", clipName = "E_Attack2", loop = false },
                new ClipMap { png = "ATTACK3", clipName = "E_Attack3", loop = false },
                new ClipMap { png = "HURT",    clipName = "E_Hurt",    loop = false },
                new ClipMap { png = "DEATH",   clipName = "E_Death",   loop = false },
                new ClipMap { png = "DEFENCE", clipName = "E_Guard",   loop = true  },
            }
        },
        new CharConfig
        {
            animFolder   = "Assets/Animations/Samurai3",
            spriteFolder = "Assets/Samurai/Samurai #3 2D Pixel Art v1.2/Samurai #3 2D Pixel Art v1.2/Samurai #3 2D Pixel Art v1.2/Sprites",
            ctrlName     = "Samurai3Ctrl.overrideController",
            maps         = StandardMaps,
        },
        new CharConfig
        {
            animFolder   = "Assets/Animations/Samurai5",
            spriteFolder = "Assets/Samurai/Samurai #5 2D Pixel Art v1.1/Samurai #5 2D Pixel Art v1.1/Samurai #5 2D Pixel Art v1.1/Sprites",
            ctrlName     = "Samurai5Ctrl.overrideController",
            maps         = StandardMaps,
        },
        new CharConfig
        {
            animFolder   = "Assets/Animations/Samurai6",
            spriteFolder = "Assets/Samurai/Samurai #6 2D Pixel Art v1.1/Samurai #6 2D Pixel Art v1.1/Samurai #6 2D Pixel Art v1.1/Sprites",
            ctrlName     = "Samurai6Ctrl.overrideController",
            maps         = StandardMaps,
        },
        new CharConfig
        {
            animFolder   = "Assets/Animations/SamuraiArcher",
            spriteFolder = "Assets/Samurai/Samurai Archer 2D Pixel Art/Samurai Archer 2D Pixel Art/Sprites/RED",
            ctrlName     = "SamuraiArcherCtrl.overrideController",
            maps = new ClipMap[]
            {
                new ClipMap { png = "IDLE",           clipName = "E_Idle",    loop = true  },
                new ClipMap { png = "RUN",            clipName = "E_Run",     loop = true  },
                new ClipMap { png = "ATTACK",         clipName = "E_Attack1", loop = false },
                new ClipMap { png = "SPECIAL ATTACK", clipName = "E_Attack2", loop = false },
                new ClipMap { png = "AIR ATTACK",     clipName = "E_Attack3", loop = false },
                new ClipMap { png = "HURT",           clipName = "E_Hurt",    loop = false },
                new ClipMap { png = "DEATH",          clipName = "E_Death",   loop = false },
                new ClipMap { png = "BLOCK",          clipName = "E_Guard",   loop = true  },
            }
        },
        new CharConfig
        {
            animFolder   = "Assets/Animations/SamuraiDemon",
            spriteFolder = "Assets/Samurai/Demon Samurai 2D Pixel Art/Demon Samurai 2D Pixel Art/Demon Samurai 2D Pixel Art/Sprites",
            ctrlName     = "SamuraiDemonCtrl.overrideController",
            maps         = StandardMaps,
        },
        new CharConfig
        {
            animFolder   = "Assets/Animations/SamuraiWolf",
            spriteFolder = "Assets/Samurai/Wolf Samurai 2D Pixel Art v1.1/Wolf Samurai 2D Pixel Art v1.1/Sprites/with_outline",
            ctrlName     = "SamuraiWolfCtrl.overrideController",
            maps = new ClipMap[]
            {
                new ClipMap { png = "IDLE",     clipName = "E_Idle",    loop = true  },
                new ClipMap { png = "RUN",      clipName = "E_Run",     loop = true  },
                new ClipMap { png = "ATTACK 1", clipName = "E_Attack1", loop = false },
                new ClipMap { png = "ATTACK 2", clipName = "E_Attack2", loop = false },
                new ClipMap { png = "ATTACK 3", clipName = "E_Attack3", loop = false },
                new ClipMap { png = "HURT",     clipName = "E_Hurt",    loop = false },
                new ClipMap { png = "DEATH",    clipName = "E_Death",   loop = false },
                new ClipMap { png = "IDLE",     clipName = "E_Guard",   loop = true  },
            }
        },
    };

    // Step1: スプライトシートのスライスだけ行う
    [MenuItem("Tools/[Step1] Slice All Character Sprites")]
    public static void Step1_SliceOnly()
    {
        foreach (var cfg in GetConfigs())
        {
            Debug.Log($"Slicing: {Path.GetFileName(cfg.animFolder)}");
            SliceSprites(cfg.spriteFolder);
        }
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorUtility.DisplayDialog("Step1 完了",
            "スライス完了！\n\n" +
            "次に Project ウィンドウで各キャラの IDLE.png を展開して\n" +
            "スプライトが正しく切れているか確認してください。\n\n" +
            "確認できたら [Step2] を実行してください。", "OK");
    }

    // Step2: クリップ＆コントローラー生成（スライス済み前提）
    [MenuItem("Tools/[Step2] Build Clips and Controllers")]
    public static void Step2_BuildOnly()
    {
        var baseCtrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(PANDA_CTRL);
        if (baseCtrl == null)
        {
            EditorUtility.DisplayDialog("エラー", "PandaController が見つかりません:\n" + PANDA_CTRL, "OK");
            return;
        }

        var sb = new System.Text.StringBuilder();
        foreach (var cfg in GetConfigs())
        {
            var charName = Path.GetFileName(cfg.animFolder);
            Debug.Log($"=== {charName} ===");
            var clips = BuildClips(cfg.spriteFolder, cfg.animFolder, cfg.maps);
            MakeOverride(baseCtrl, clips, cfg.animFolder + "/" + cfg.ctrlName);
            sb.AppendLine($"{charName}: {clips.Count}クリップ");
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorUtility.DisplayDialog("Step2 完了", "クリップ＆コントローラー生成完了！\n\n" + sb, "OK");
    }

    // 旧：一括実行（互換性のため残す）
    [MenuItem("Tools/Generate All Character Anims")]
    public static void Generate()
    {
        Step1_SliceOnly();
        Step2_BuildOnly();
    }

    // =========================================================
    // スプライトスライス
    // チカチカ防止: 全フレームで共通の Y 範囲を使い矩形高さを統一
    // 浮き防止: pivot(0.5, 0) = 水平中央・垂直下端（足元）
    // =========================================================
    static readonly HashSet<string> SkipKeywords = new HashSet<string>
        { "(", "DUST", "SHURIKEN", "JUMP", "DASH", "THROW", "SHOUT", "STRONG" };

    static void SliceSprites(string folder)
    {
        var factory = new SpriteDataProviderFactories();
        factory.Init();

        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var fn   = Path.GetFileNameWithoutExtension(path).ToUpper();

            bool skip = false;
            foreach (var kw in SkipKeywords) if (fn.Contains(kw)) { skip = true; break; }
            if (skip) continue;

            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) continue;

            imp.spriteImportMode    = SpriteImportMode.Multiple;
            imp.spritePixelsPerUnit = 100f;
            imp.filterMode          = FilterMode.Point;
            imp.textureCompression  = TextureImporterCompression.Uncompressed;
            imp.SaveAndReimport();

            var prov = factory.GetSpriteEditorDataProviderFromObject(imp);
            prov.InitSpriteEditorDataProvider();
            var tex = prov.GetDataProvider<ITextureDataProvider>().GetReadableTexture2D();
            if (tex == null) continue;

            var rects = TightSliceUniform(tex, fn);
            if (rects.Length == 0) continue;

            prov.SetSpriteRects(rects);
            prov.Apply();
            imp.SaveAndReimport();
            Debug.Log($"Sliced: {fn} → {rects.Length}フレーム, Y=[{rects[0].rect.y},{rects[0].rect.yMax}]");
        }
    }

    /// <summary>
    /// チカチカ防止版スライス。
    /// ・X方向: 列スキャンでフレーム境界を検出（可変幅）
    /// ・Y方向: 全フレームの共通 yMin/yMax を使い、全フレーム同一高さにする
    /// ・pivot: (0.5, 0) = 中央・足元
    /// </summary>
    static SpriteRect[] TightSliceUniform(Texture2D tex, string baseName)
    {
        var pixels = tex.GetPixels32();
        int w = tex.width, h = tex.height;

        bool ColEmpty(int x)
        {
            for (int y = 0; y < h; y++)
                if (pixels[y * w + x].a > 10) return false;
            return true;
        }

        // X 方向フレーム境界検出
        var frames = new List<(int x0, int x1)>();
        int st = -1;
        for (int x = 0; x <= w; x++)
        {
            bool empty = (x == w) || ColEmpty(x);
            if (!empty && st < 0) st = x;
            else if (empty && st >= 0) { frames.Add((st, x - 1)); st = -1; }
        }
        if (frames.Count == 0) return new SpriteRect[0];

        // 全フレーム共通の Y 範囲を求める（チカチカ防止の核心）
        int globalYMin = h, globalYMax = -1;
        foreach (var (x0, x1) in frames)
        {
            for (int y = 0; y < h; y++)
                for (int x = x0; x <= x1; x++)
                    if (pixels[y * w + x].a > 10)
                    {
                        if (y < globalYMin) globalYMin = y;
                        if (y > globalYMax) globalYMax = y;
                    }
        }
        if (globalYMax < 0) return new SpriteRect[0];

        int rectH = globalYMax - globalYMin + 1;

        var result = new List<SpriteRect>();
        for (int fi = 0; fi < frames.Count; fi++)
        {
            var (x0, x1) = frames[fi];
            result.Add(new SpriteRect
            {
                name      = $"{baseName}_{fi}",
                rect      = new Rect(x0, globalYMin, x1 - x0 + 1, rectH),
                pivot     = new Vector2(0.5f, 0f),   // 中央・足元
                alignment = SpriteAlignment.BottomCenter,
            });
        }
        return result.ToArray();
    }

    // =========================================================
    // AnimationClip 生成
    // =========================================================
    static Dictionary<string, AnimationClip> BuildClips(string spriteFolder, string outFolder, ClipMap[] maps)
    {
        var result  = new Dictionary<string, AnimationClip>();
        var binding = EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite");

        foreach (var m in maps)
        {
            if (result.ContainsKey(m.clipName)) continue;

            var pngPath = spriteFolder + "/" + m.png + ".png";
            var sprites = LoadSprites(pngPath);
            if (sprites.Count == 0) { Debug.LogWarning($"スプライトなし: {pngPath}"); continue; }

            var clip     = new AnimationClip { frameRate = 12f };
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = m.loop;
            AnimationUtility.SetAnimationClipSettings(clip, settings);

            var keys = new ObjectReferenceKeyframe[sprites.Count];
            for (int i = 0; i < sprites.Count; i++)
                keys[i] = new ObjectReferenceKeyframe { time = i / 12f, value = sprites[i] };
            AnimationUtility.SetObjectReferenceCurve(clip, binding, keys);

            var dest = $"{outFolder}/{m.clipName}.anim";
            AssetDatabase.DeleteAsset(dest);
            AssetDatabase.CreateAsset(clip, dest);
            result[m.clipName] = clip;
            Debug.Log($"Clip: {m.clipName} ({sprites.Count}f, loop={m.loop})");
        }
        return result;
    }

    static List<Sprite> LoadSprites(string pngPath)
    {
        var list = new List<Sprite>();
        foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(pngPath))
            if (obj is Sprite s) list.Add(s);
        list.Sort((a, b) => ExtractIdx(a.name).CompareTo(ExtractIdx(b.name)));
        return list;
    }

    static int ExtractIdx(string name)
    {
        int i = name.LastIndexOf('_');
        return i >= 0 && int.TryParse(name.Substring(i + 1), out int n) ? n : 0;
    }

    // =========================================================
    // OverrideController 生成
    // =========================================================
    static void MakeOverride(AnimatorController baseCtrl,
        Dictionary<string, AnimationClip> clips, string path)
    {
        var oc   = new AnimatorOverrideController(baseCtrl);
        var list = new List<KeyValuePair<AnimationClip, AnimationClip>>();
        oc.GetOverrides(list);

        for (int i = 0; i < list.Count; i++)
            if (list[i].Key != null && clips.TryGetValue(list[i].Key.name, out var nc))
                list[i] = new KeyValuePair<AnimationClip, AnimationClip>(list[i].Key, nc);

        oc.ApplyOverrides(list);
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(oc, path);
    }
}
