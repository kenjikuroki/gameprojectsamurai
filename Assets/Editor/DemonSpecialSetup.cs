using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.U2D.Sprites;
using UnityEngine;

/// <summary>
/// Demon Samurai の SHOUT / JUMP ATTACK アニメを追加し
/// DemonSamuraiController に Shout・JumpAttack ステートを差し込むツール。
/// Tools > Demon > SHOUT & JUMP ATTACK 追加 から実行。
/// </summary>
public class DemonSpecialSetup
{
    const string DS_BASE   = "Assets/Samurai/Demon Samurai 2D Pixel Art/Demon Samurai 2D Pixel Art/Demon Samurai 2D Pixel Art/Sprites";
    const string OUT_DS    = "Assets/Animations/SamuraiDemon";
    const string CTRL_PATH = "Assets/Animations/SamuraiDemon/DemonSamuraiController.controller";
    const float  FPS       = 12f;

    [MenuItem("Tools/Demon/SHOUT ＆ JUMP ATTACK 追加")]
    public static void AddSpecialActions()
    {
        // 1. スプライトスライス＋ピボット修正
        SliceAndFix($"{DS_BASE}/SHOUT.png");
        SliceAndFix($"{DS_BASE}/JUMP ATTACK.png");
        AssetDatabase.Refresh();

        // 2. アニメクリップ作成
        var shoutClip = BuildClip("SHOUT",       "DS_Shout",      loop: false);
        var jaClip    = BuildClip("JUMP ATTACK",  "DS_JumpAttack", loop: false);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 3. コントローラーに追加
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(CTRL_PATH);
        if (ctrl == null)
        {
            Debug.LogError($"[DemonSpecial] コントローラーが見つかりません: {CTRL_PATH}\n"
                         + "先に 'Tools > Generate Enemy Skin Anims' を実行してください。");
            return;
        }
        AddToController(ctrl, shoutClip, jaClip);

        AssetDatabase.SaveAssets();
        Debug.Log("✅ Demon SHOUT & JUMP ATTACK 追加完了");
        EditorUtility.DisplayDialog("完了",
            "Demon に SHOUT & JUMP ATTACK を追加しました。\n" +
            "EnemyAI Inspector の [オプションアクション] で\n" +
            "Can Shout / Can Jump Attack をオンにしてください。", "OK");
    }

    // -------------------------------------------------------
    //  スプライトスライス（タイトスライス＋足元ピボット）
    // -------------------------------------------------------
    static void SliceAndFix(string assetPath)
    {
        var imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (imp == null) { Debug.LogWarning($"[DemonSpecial] 見つかりません: {assetPath}"); return; }

        imp.spriteImportMode    = SpriteImportMode.Multiple;
        imp.spritePixelsPerUnit = 100f;
        imp.filterMode          = FilterMode.Point;
        imp.textureCompression  = TextureImporterCompression.Uncompressed;
        imp.mipmapEnabled       = false;
        imp.alphaIsTransparency = true;
        imp.isReadable          = true;
        imp.SaveAndReimport();

        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        if (tex == null) return;

        var factory = new SpriteDataProviderFactories();
        factory.Init();
        var dp = factory.GetSpriteEditorDataProviderFromObject(imp);
        dp.InitSpriteEditorDataProvider();

        // タイトスライス（空列でフレームを分割）
        string bn    = System.IO.Path.GetFileNameWithoutExtension(assetPath);
        var rects    = TightSlice(tex, bn);
        if (rects.Length == 0)
        {
            Debug.LogWarning($"[DemonSpecial] フレームが検出できませんでした: {assetPath}");
            return;
        }

        // 足元ピボットを計算
        var texProv = dp.GetDataProvider<ITextureDataProvider>();
        var readTex = texProv?.GetReadableTexture2D();
        if (readTex != null)
        {
            var pixels  = readTex.GetPixels32();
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
                foreach (var r in rects)
                {
                    r.pivot     = new Vector2(0.5f, pivotY);
                    r.alignment = SpriteAlignment.Custom;
                }
            }
        }

        dp.SetSpriteRects(rects);
        dp.Apply();
        (dp.targetObject as AssetImporter)?.SaveAndReimport();
        Debug.Log($"[DemonSpecial] スライス完了: {bn} ({rects.Length} フレーム)");
    }

    /// <summary>空列を境界としてフレームを検出するタイトスライス</summary>
    static SpriteRect[] TightSlice(Texture2D tex, string baseName)
    {
        var pixels = tex.GetPixels32();
        int w = tex.width, h = tex.height;

        // 各列が全透明かどうかを判定
        var empty = new bool[w];
        for (int x = 0; x < w; x++)
        {
            bool allAlpha = true;
            for (int y = 0; y < h; y++)
                if (pixels[y * w + x].a > 10) { allAlpha = false; break; }
            empty[x] = allAlpha;
        }

        // 連続した非空列のブロックをフレームとして収集
        var frames = new List<(int x0, int x1)>();
        bool inFrame = false;
        int fs = 0;
        for (int x = 0; x < w; x++)
        {
            if (!empty[x] && !inFrame) { inFrame = true; fs = x; }
            else if (empty[x] && inFrame) { inFrame = false; frames.Add((fs, x - 1)); }
        }
        if (inFrame) frames.Add((fs, w - 1));

        var result = new SpriteRect[frames.Count];
        for (int i = 0; i < frames.Count; i++)
        {
            result[i] = new SpriteRect
            {
                name      = $"{baseName}_{i}",
                rect      = new Rect(frames[i].x0, 0, frames[i].x1 - frames[i].x0 + 1, h),
                pivot     = new Vector2(0.5f, 0f),
                alignment = SpriteAlignment.BottomCenter,
            };
        }
        return result;
    }

    // -------------------------------------------------------
    //  アニメクリップ生成
    // -------------------------------------------------------
    static AnimationClip BuildClip(string pngName, string clipName, bool loop)
    {
        string path    = $"{DS_BASE}/{pngName}.png";
        var sprites    = AssetDatabase.LoadAllAssetsAtPath(path)
            .OfType<Sprite>()
            .OrderBy(s => { int i = s.name.LastIndexOf('_'); return i >= 0 && int.TryParse(s.name[(i+1)..], out int n) ? n : 0; })
            .ToArray();

        if (sprites.Length == 0)
        {
            Debug.LogError($"[DemonSpecial] スプライトなし: {path}　先にスライスを確認してください。");
            return null;
        }

        var clip     = new AnimationClip { frameRate = FPS, name = clipName };
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = loop;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        clip.wrapMode = loop ? WrapMode.Loop : WrapMode.ClampForever;

        var keys    = new ObjectReferenceKeyframe[sprites.Length];
        for (int i = 0; i < sprites.Length; i++)
            keys[i] = new ObjectReferenceKeyframe { time = i / FPS, value = sprites[i] };

        var binding = EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite");
        AnimationUtility.SetObjectReferenceCurve(clip, binding, keys);

        string savePath = $"{OUT_DS}/{clipName}.anim";
        AssetDatabase.DeleteAsset(savePath);
        AssetDatabase.CreateAsset(clip, savePath);
        Debug.Log($"[DemonSpecial] クリップ作成: {savePath} ({sprites.Length} フレーム)");
        return AssetDatabase.LoadAssetAtPath<AnimationClip>(savePath);
    }

    // -------------------------------------------------------
    //  AnimatorController にステート＆パラメータを追加
    // -------------------------------------------------------
    static void AddToController(AnimatorController ctrl, AnimationClip shoutClip, AnimationClip jaClip)
    {
        // Animator ウィンドウを閉じて NullRef を防ぐ
        foreach (var w in Resources.FindObjectsOfTypeAll<EditorWindow>())
            if (w.GetType().Name == "AnimatorControllerTool") w.Close();

        var sm = ctrl.layers[0].stateMachine;

        // ---- パラメータ追加（重複チェック）----
        if (!ctrl.parameters.Any(p => p.name == "Shout"))
            ctrl.AddParameter("Shout",      AnimatorControllerParameterType.Trigger);
        if (!ctrl.parameters.Any(p => p.name == "JumpAttack"))
            ctrl.AddParameter("JumpAttack", AnimatorControllerParameterType.Trigger);

        // Idle ステートを検索（TrExit の遷移先）
        AnimatorState idleState = null;
        foreach (var cs in sm.states)
            if (cs.state.name == "Idle") { idleState = cs.state; break; }

        // ---- Shout ステート ----
        if (shoutClip != null && !sm.states.Any(s => s.state.name == "Shout"))
        {
            var sShout = sm.AddState("Shout", new Vector3(480, 490));
            sShout.motion              = shoutClip;
            sShout.writeDefaultValues  = true;

            var t1 = sm.AddAnyStateTransition(sShout);
            t1.AddCondition(AnimatorConditionMode.If, 0, "Shout");
            t1.duration = 0f; t1.hasExitTime = false; t1.canTransitionToSelf = false;

            if (idleState != null)
            {
                var t2 = sShout.AddTransition(idleState);
                t2.hasExitTime = true; t2.exitTime = 0.95f; t2.duration = 0f;
            }
            Debug.Log("[DemonSpecial] Shout ステート追加");
        }
        else
        {
            Debug.Log("[DemonSpecial] Shout ステートは既に存在します（スキップ）");
        }

        // ---- JumpAttack ステート ----
        if (jaClip != null && !sm.states.Any(s => s.state.name == "JumpAttack"))
        {
            var sJA = sm.AddState("JumpAttack", new Vector3(680, 490));
            sJA.motion             = jaClip;
            sJA.writeDefaultValues = true;

            var t1 = sm.AddAnyStateTransition(sJA);
            t1.AddCondition(AnimatorConditionMode.If, 0, "JumpAttack");
            t1.duration = 0f; t1.hasExitTime = false; t1.canTransitionToSelf = false;

            if (idleState != null)
            {
                var t2 = sJA.AddTransition(idleState);
                t2.hasExitTime = true; t2.exitTime = 0.95f; t2.duration = 0f;
            }
            Debug.Log("[DemonSpecial] JumpAttack ステート追加");
        }
        else
        {
            Debug.Log("[DemonSpecial] JumpAttack ステートは既に存在します（スキップ）");
        }

        EditorUtility.SetDirty(ctrl);
    }
}
