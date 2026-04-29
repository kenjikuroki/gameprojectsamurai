using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.Animations;

public class GenerateEnemyAnims
{
    static readonly string DS_BASE = "Assets/Samurai/Demon Samurai 2D Pixel Art/Demon Samurai 2D Pixel Art/Demon Samurai 2D Pixel Art/Sprites";
    static readonly string S6_BASE = "Assets/Samurai/Samurai #6 2D Pixel Art v1.1/Samurai #6 2D Pixel Art v1.1/Samurai #6 2D Pixel Art v1.1/Sprites";
    static readonly string OUT_DS  = "Assets/Animations/DemonSamurai";
    static readonly string OUT_S6  = "Assets/Animations/Samurai6";
    static readonly string PANDA_CTRL = "Assets/Animations/Enemy/PandaController.controller";

    // (pngファイル名, 対応するE_*クリップ名, ループ)
    static readonly (string png, string clipName, bool loop)[] Anims =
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

    [MenuItem("Tools/Generate Enemy Skin Anims")]
    public static void Generate()
    {
        EnsureFolder(OUT_DS);
        EnsureFolder(OUT_S6);

        // パンダと完全同一のPPU=100に統一（足元Y位置を揃えるため）
        SetPPU(S6_BASE, 100f);
        SetPPU(DS_BASE, 100f);

        // ピボットをパンダに合わせて底辺左(0,0)に設定
        FixPivots(DS_BASE);
        FixPivots(S6_BASE);

        var dsClips = BuildClips(DS_BASE, OUT_DS, "DS");
        var s6Clips = BuildClips(S6_BASE, OUT_S6, "S6");

        CreateStandaloneController(dsClips, OUT_DS + "/DemonSamuraiController.controller");
        CreateStandaloneController(s6Clips, OUT_S6 + "/Samurai6Controller.controller");

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        EditorUtility.DisplayDialog("完了",
            "生成完了！\n\n" +
            "【enamey_1】Animator の Controller に\n  Samurai6Controller をドラッグ\n\n" +
            "【enamey_2】Animator の Controller に\n  DemonSamuraiController をドラッグ\n\n" +
            "さらに各敵の Sprite Renderer の Sprite を\n  対応キャラの IDLE_0 に変更してください。", "OK");
    }

    // ---- 足元ピボットを再計算して設定 ----
    static void FixPivots(string folder)
    {
        var factory = new UnityEditor.U2D.Sprites.SpriteDataProviderFactories();
        factory.Init();

        var guids = AssetDatabase.FindAssets("t:Texture2D", new[] { folder });
        foreach (var guid in guids)
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var imp  = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) continue;

            var provider = factory.GetSpriteEditorDataProviderFromObject(imp);
            provider.InitSpriteEditorDataProvider();

            var texProvider = provider.GetDataProvider<UnityEditor.U2D.Sprites.ITextureDataProvider>();
            var tex = texProvider.GetReadableTexture2D();
            if (tex == null) continue;

            // 足元行を検出
            var pixels = tex.GetPixels32();
            int w = tex.width, h = tex.height;
            int footRow = -1;
            for (int y = 0; y < h; y++)
            {
                bool rowEmpty = true;
                for (int x = 0; x < w; x++)
                    if (pixels[y * w + x].a > 10) { rowEmpty = false; break; }
                if (!rowEmpty) { footRow = y; break; }
            }
            if (footRow < 0) continue;
            float pivotY = (float)footRow / h;

            var rects = provider.GetSpriteRects();
            foreach (var r in rects)
            {
                r.pivot     = new Vector2(0.5f, pivotY);
                r.alignment = SpriteAlignment.Custom;
            }
            provider.SetSpriteRects(rects);
            provider.Apply();
            imp.SaveAndReimport();
            Debug.Log($"FixPivots: {System.IO.Path.GetFileName(path)} footRow={footRow} pivotY={pivotY:F3}");
        }
    }

    // ---- PPU 一括設定 ----
    static void SetPPU(string folder, float ppu)
    {
        var guids = AssetDatabase.FindAssets("t:Texture2D", new[] { folder });
        foreach (var guid in guids)
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var imp  = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) continue;
            if (Mathf.Abs(imp.spritePixelsPerUnit - ppu) > 0.1f)
            {
                imp.spritePixelsPerUnit = ppu;
                imp.SaveAndReimport();
            }
        }
    }

    // ---- AnimationClip 生成 ----
    static Dictionary<string, AnimationClip> BuildClips(string spritesBase, string outFolder, string prefix)
    {
        var result = new Dictionary<string, AnimationClip>();
        foreach (var (png, clipName, loop) in Anims)
        {
            var pngPath    = spritesBase + "/" + png + ".png";
            var spriteList = LoadSprites(pngPath);
            if (spriteList.Count == 0) { Debug.LogWarning($"[{prefix}] スプライトなし: {pngPath}"); continue; }

            var clip = new AnimationClip { frameRate = 12f };
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = loop;
            AnimationUtility.SetAnimationClipSettings(clip, settings);

            var binding = EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite");
            var keys = new ObjectReferenceKeyframe[spriteList.Count];
            for (int i = 0; i < spriteList.Count; i++)
                keys[i] = new ObjectReferenceKeyframe { time = i / 12f, value = spriteList[i] };
            AnimationUtility.SetObjectReferenceCurve(clip, binding, keys);

            var clipPath = $"{outFolder}/{prefix}_{clipName}.anim";
            // 既存なら削除して上書き
            if (AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath) != null)
                AssetDatabase.DeleteAsset(clipPath);
            AssetDatabase.CreateAsset(clip, clipPath);
            result[clipName] = clip;
            Debug.Log($"[{prefix}] {clipPath} ({spriteList.Count}フレーム)");
        }
        return result;
    }

    // ---- 独立した AnimatorController を PandaController からコピーして生成 ----
    static void CreateStandaloneController(Dictionary<string, AnimationClip> clips, string savePath)
    {
        // PandaController をコピーして独立コントローラーを作成
        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(savePath) != null)
            AssetDatabase.DeleteAsset(savePath);

        AssetDatabase.CopyAsset(PANDA_CTRL, savePath);
        AssetDatabase.SaveAssets();

        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(savePath);
        if (ctrl == null) { Debug.LogError($"コントローラーのコピー失敗: {savePath}"); return; }

        // 全ステートのクリップを差し替え
        foreach (var layer in ctrl.layers)
            ReplaceClipsInStateMachine(layer.stateMachine, clips);

        EditorUtility.SetDirty(ctrl);
        AssetDatabase.SaveAssets();
        Debug.Log($"Standalone controller: {savePath}");
    }

    static void ReplaceClipsInStateMachine(AnimatorStateMachine sm, Dictionary<string, AnimationClip> clips)
    {
        foreach (var state in sm.states)
        {
            if (state.state.motion is AnimationClip clip && clips.TryGetValue(clip.name, out var newClip))
                state.state.motion = newClip;
        }
        foreach (var sub in sm.stateMachines)
            ReplaceClipsInStateMachine(sub.stateMachine, clips);
    }

    // ---- スプライトを番号順でロード ----
    static List<Sprite> LoadSprites(string pngPath)
    {
        var list = new List<Sprite>();
        foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(pngPath))
            if (obj is Sprite s) list.Add(s);
        list.Sort((a, b) => ExtractIndex(a.name).CompareTo(ExtractIndex(b.name)));
        return list;
    }

    static int ExtractIndex(string name)
    {
        int idx = name.LastIndexOf('_');
        return idx >= 0 && int.TryParse(name.Substring(idx + 1), out int n) ? n : 0;
    }

    static void EnsureFolder(string path)
    {
        var parts   = path.Split('/');
        var current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            var next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next))
                AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }
}
