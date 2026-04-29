using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.U2D.Sprites;
using UnityEngine;

/// <summary>
/// Samurai3（Samurai #3 2D Pixel Art v1.2）に
/// DASH / DASH ATTACK / STRONG ATTACK / THROW（アニメのみ）を追加するエディタツール。
/// Tools > Samurai3 > DASH・STRONG ATTACK・THROW セットアップ から実行。
/// </summary>
public class Samurai3SpecialSetup
{
    const string SPRITE_BASE = "Assets/Samurai/Samurai #3 2D Pixel Art v1.2/Samurai #3 2D Pixel Art v1.2/Samurai #3 2D Pixel Art v1.2/Sprites";
    const string OUT_PATH    = "Assets/Animations/Samurai3";
    const string CTRL_PATH   = "Assets/Animations/Samurai3/PandaController.controller";
    const float  FPS         = 12f;
    const float  PPU         = 100f;

    [MenuItem("Tools/Samurai3/DASH・STRONG ATTACK・THROW セットアップ")]
    public static void SetupAll()
    {
        // 1. スプライトスライス
        foreach (var name in new[] { "DASH", "DASH ATTACK", "STRONG ATTACK", "THROW" })
            SliceAndFix($"{SPRITE_BASE}/{name}.png");
        AssetDatabase.Refresh();

        // 2. アニメクリップ作成
        var dashClip        = BuildClip("DASH",          "S3_Dash",         loop: false);
        var dashAtkClip     = BuildClip("DASH ATTACK",   "S3_DashAttack",   loop: false);
        var strongAtkClip   = BuildClip("STRONG ATTACK", "S3_StrongAttack", loop: false);
        var throwClip       = BuildClip("THROW",         "S3_Throw",        loop: false);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 3. AnimatorController にステート追加
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(CTRL_PATH);
        if (ctrl == null)
        {
            Debug.LogError($"[Samurai3Special] Controller が見つかりません: {CTRL_PATH}");
            return;
        }
        AddToController(ctrl, dashClip, dashAtkClip, strongAtkClip, throwClip);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("✅ Samurai3 DASH・STRONG ATTACK・THROW セットアップ完了");
        EditorUtility.DisplayDialog("完了",
            "Samurai3 に追加しました:\n" +
            "  DASH / DASH ATTACK / STRONG ATTACK / THROW\n\n" +
            "EnemyAI Inspector の [オプションアクション] で各フラグをオンに。\n" +
            "THROW アニメのタイミング用に\n" +
            "  Throw Clip → S3_Throw.anim をセットしてください。",
            "OK");
    }

    // -------------------------------------------------------
    //  スプライトスライス（タイトスライス＋足元ピボット）
    // -------------------------------------------------------
    static void SliceAndFix(string assetPath)
    {
        var imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (imp == null) { Debug.LogWarning($"[Samurai3Special] 見つかりません: {assetPath}"); return; }

        imp.spriteImportMode    = SpriteImportMode.Multiple;
        imp.spritePixelsPerUnit = PPU;
        imp.filterMode          = FilterMode.Point;
        imp.textureCompression  = TextureImporterCompression.Uncompressed;
        imp.mipmapEnabled       = false;
        imp.alphaIsTransparency = true;
        imp.isReadable          = true;
        imp.SaveAndReimport();

        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        if (tex == null) return;

        string bn  = System.IO.Path.GetFileNameWithoutExtension(assetPath);
        var rects  = TightSlice(tex, bn);
        if (rects.Length == 0) { Debug.LogWarning($"[Samurai3Special] フレーム未検出: {assetPath}"); return; }

        var factory = new SpriteDataProviderFactories();
        factory.Init();
        var dp = factory.GetSpriteEditorDataProviderFromObject(imp);
        dp.InitSpriteEditorDataProvider();

        // 足元ピボット
        var texProv = dp.GetDataProvider<ITextureDataProvider>();
        var readTex = texProv?.GetReadableTexture2D();
        if (readTex != null)
        {
            var pixels = readTex.GetPixels32();
            int w = readTex.width, h = readTex.height;
            int footRow = -1;
            for (int y = 0; y < h; y++)
            {
                bool empty = true;
                for (int x = 0; x < w; x++)
                    if (pixels[y * w + x].a > 10) { empty = false; break; }
                if (!empty) { footRow = y; break; }
            }
            if (footRow >= 0)
            {
                float pivotY = (float)footRow / h;
                foreach (var r in rects) { r.pivot = new Vector2(0.5f, pivotY); r.alignment = SpriteAlignment.Custom; }
            }
        }

        dp.SetSpriteRects(rects);
        dp.Apply();
        (dp.targetObject as AssetImporter)?.SaveAndReimport();
        Debug.Log($"[Samurai3Special] スライス: {bn} ({rects.Length}フレーム)");
    }

    static SpriteRect[] TightSlice(Texture2D tex, string baseName)
    {
        var pixels = tex.GetPixels32();
        int w = tex.width, h = tex.height;

        var empty = new bool[w];
        for (int x = 0; x < w; x++)
        {
            bool allAlpha = true;
            for (int y = 0; y < h; y++) if (pixels[y * w + x].a > 10) { allAlpha = false; break; }
            empty[x] = allAlpha;
        }

        var frames = new List<(int x0, int x1)>();
        bool inFrame = false; int fs = 0;
        for (int x = 0; x < w; x++)
        {
            if (!empty[x] && !inFrame) { inFrame = true; fs = x; }
            else if (empty[x] && inFrame) { inFrame = false; frames.Add((fs, x - 1)); }
        }
        if (inFrame) frames.Add((fs, w - 1));

        var result = new SpriteRect[frames.Count];
        for (int i = 0; i < frames.Count; i++)
            result[i] = new SpriteRect
            {
                name      = $"{baseName}_{i}",
                rect      = new Rect(frames[i].x0, 0, frames[i].x1 - frames[i].x0 + 1, h),
                pivot     = new Vector2(0.5f, 0f),
                alignment = SpriteAlignment.BottomCenter,
            };
        return result;
    }

    // -------------------------------------------------------
    //  アニメクリップ生成
    // -------------------------------------------------------
    static AnimationClip BuildClip(string pngName, string clipName, bool loop)
    {
        string path = $"{SPRITE_BASE}/{pngName}.png";
        var sprites = AssetDatabase.LoadAllAssetsAtPath(path)
            .OfType<Sprite>()
            .OrderBy(s => { int i = s.name.LastIndexOf('_'); return i >= 0 && int.TryParse(s.name[(i+1)..], out int n) ? n : 0; })
            .ToArray();

        if (sprites.Length == 0)
        {
            Debug.LogError($"[Samurai3Special] スプライトなし: {path}");
            return null;
        }

        var clip     = new AnimationClip { frameRate = FPS, name = clipName };
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = loop;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        clip.wrapMode = loop ? WrapMode.Loop : WrapMode.ClampForever;

        var keys = new ObjectReferenceKeyframe[sprites.Length];
        for (int i = 0; i < sprites.Length; i++)
            keys[i] = new ObjectReferenceKeyframe { time = i / FPS, value = sprites[i] };

        var binding = EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite");
        AnimationUtility.SetObjectReferenceCurve(clip, binding, keys);

        string savePath = $"{OUT_PATH}/{clipName}.anim";
        AssetDatabase.DeleteAsset(savePath);
        AssetDatabase.CreateAsset(clip, savePath);
        Debug.Log($"[Samurai3Special] クリップ: {savePath} ({sprites.Length}フレーム)");
        return AssetDatabase.LoadAssetAtPath<AnimationClip>(savePath);
    }

    // -------------------------------------------------------
    //  AnimatorController にステート追加
    // -------------------------------------------------------
    static void AddToController(AnimatorController ctrl,
        AnimationClip dashClip, AnimationClip dashAtkClip,
        AnimationClip strongAtkClip, AnimationClip throwClip)
    {
        foreach (var w in Resources.FindObjectsOfTypeAll<EditorWindow>())
            if (w.GetType().Name == "AnimatorControllerTool") w.Close();

        var sm = ctrl.layers[0].stateMachine;

        // パラメータ追加（重複チェック）
        void AddTrigger(string name)
        {
            if (!ctrl.parameters.Any(p => p.name == name))
                ctrl.AddParameter(name, AnimatorControllerParameterType.Trigger);
        }
        AddTrigger("Dash");
        AddTrigger("DashAttack");
        AddTrigger("StrongAttack");
        AddTrigger("Throw");

        // Idle ステートを検索
        AnimatorState idleState = null;
        foreach (var cs in sm.states)
            if (cs.state.name == "Idle") { idleState = cs.state; break; }

        // ステート追加ヘルパー
        void AddState(string name, AnimationClip clip, string trigger, Vector3 pos)
        {
            if (sm.states.Any(s => s.state.name == name))
            {
                Debug.Log($"[Samurai3Special] {name} は既存のためスキップ"); return;
            }
            if (clip == null) { Debug.LogWarning($"[Samurai3Special] クリップ null: {name}"); return; }

            var s = sm.AddState(name, pos);
            s.motion = clip;
            s.writeDefaultValues = true;

            var t1 = sm.AddAnyStateTransition(s);
            t1.AddCondition(AnimatorConditionMode.If, 0, trigger);
            t1.duration = 0f; t1.hasExitTime = false; t1.canTransitionToSelf = false;

            if (idleState != null)
            {
                var t2 = s.AddTransition(idleState);
                t2.hasExitTime = true; t2.exitTime = 0.95f; t2.duration = 0f;
            }
            Debug.Log($"[Samurai3Special] ステート追加: {name}");
        }

        AddState("Dash",         dashClip,      "Dash",         new Vector3(480, 490));
        AddState("DashAttack",   dashAtkClip,   "DashAttack",   new Vector3(680, 490));
        AddState("StrongAttack", strongAtkClip, "StrongAttack", new Vector3(880, 490));
        AddState("Throw",        throwClip,     "Throw",        new Vector3(1080, 490));

        EditorUtility.SetDirty(ctrl);
    }
}
