using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.U2D.Sprites;
using UnityEngine;

/// <summary>
/// Samurai Panda に DASH / DASH ATTACK / PARRY / FEINT を追加するエディタツール。
/// Tools > Panda メニューから実行。
///
/// EnemyAI の canDash / canDashAttack / canParry / feintTrickProb をオンにするだけで動作します。
/// </summary>
public class PandaSpecialSetup
{
    const string SPRITE_BASE = "Assets/Samurai/Samurai Panda 2D Pixel Art/Samurai Panda 2D Pixel Art/Samurai Panda 2D Pixel Art/Sprites";
    const string OUT_PATH    = "Assets/Animations/SamuraiPanda";
    const string CTRL_PATH   = "Assets/Animations/SamuraiPanda/PandaController.controller";
    const float  FPS         = 12f;
    const float  PPU         = 100f;

    [MenuItem("Tools/Panda/DASH・DASH ATTACK セットアップ")]
    public static void SetupAll()
    {
        // 1. スプライトスライス
        SliceAndFix($"{SPRITE_BASE}/DASH.png");
        SliceAndFix($"{SPRITE_BASE}/DASH ATTACK.png");
        AssetDatabase.Refresh();

        // 2. アニメクリップ作成
        var dashClip    = BuildClip("DASH",        "P_Dash",        loop: false);
        var dashAtkClip = BuildClip("DASH ATTACK", "P_DashAttack",  loop: false);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 3. PandaController にステート追加
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(CTRL_PATH);
        if (ctrl == null)
        {
            Debug.LogError($"[PandaSpecial] Controller が見つかりません: {CTRL_PATH}");
            return;
        }
        AddToController(ctrl, dashClip, dashAtkClip);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("✅ Panda DASH・DASH ATTACK セットアップ完了");
        EditorUtility.DisplayDialog("完了",
            "Panda に DASH / DASH ATTACK を追加しました。\n\n" +
            "EnemyAI Inspector の [オプションアクション] で\n" +
            "  Can Dash / Can Dash Attack をオンにしてください。",
            "OK");
    }

    // -------------------------------------------------------
    //  ATTACK 1・2・3 ピボット修復
    //  スライス構造は変えず、ピボットだけを DASH 基準で修正する
    // -------------------------------------------------------
    [MenuItem("Tools/Panda/ATTACK 1・2・3 ピボット修復")]
    public static void RepairAttackPivots()
    {
        // ---------------------------------------------------------------
        // IDLE（未加工・正常）のピボット絶対Y を基準にする。
        //
        // IDLE: rect.y=3, H=45, pivot=Center(0.5,0.5)
        //   → Sprite.pivot.y (pixels from rect bottom) = 0.5 × 45 = 22.5
        //   → 絶対Y = rect.y + pivot.y(px) = 3 + 22.5 = 25.5
        //
        // ATTACK(TightSlice済み): rect.y=0, H=64
        //   → 正規化pivot.y = 25.5 / 64 ≈ 0.398
        //
        // こうすることで「どのアニメでもキャラ中心が同じ世界座標」になる。
        // ---------------------------------------------------------------
        string idlePath = $"{SPRITE_BASE}/IDLE.png";
        var idleSprites = AssetDatabase.LoadAllAssetsAtPath(idlePath)
            .OfType<Sprite>()
            .OrderBy(s => { int i = s.name.LastIndexOf('_');
                            return i >= 0 && int.TryParse(s.name[(i+1)..], out int n) ? n : 0; })
            .ToArray();

        if (idleSprites.Length == 0)
        {
            Debug.LogError("[PandaSpecial] IDLE.png のスプライトが見つかりません。");
            return;
        }

        // Sprite.pivot.y = rect 左下からのピクセル数（Unity docs: "specified in pixels"）
        var   idleRef      = idleSprites[0];
        float pivotAbsY    = idleRef.rect.y + idleRef.pivot.y;   // テクスチャ絶対Y（ピクセル）
        Debug.Log($"[PandaSpecial] IDLE 基準 pivotAbsY = {pivotAbsY:F2} px" +
                  $"  (rect.y={idleRef.rect.y:F0}, pivot.y(px)={idleRef.pivot.y:F2})");

        ApplyAbsolutePivotY($"{SPRITE_BASE}/ATTACK 1.png", pivotAbsY);
        ApplyAbsolutePivotY($"{SPRITE_BASE}/ATTACK 2.png", pivotAbsY);
        ApplyAbsolutePivotY($"{SPRITE_BASE}/ATTACK 3.png", pivotAbsY);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("✅ ATTACK 1・2・3 ピボット修復完了（IDLE 絶対Y基準）");
        EditorUtility.DisplayDialog("完了",
            "ATTACK 1・2・3 の全フレームのピボットを\n" +
            "IDLE の絶対Y位置に合わせて修復しました。\n\n" +
            "プレイしてガクつきが解消されているか確認してください。",
            "OK");
    }

    /// <summary>
    /// 全フレームのピボットを、指定した「テクスチャ絶対Y（ピクセル）」に合わせて設定する。
    /// SpriteRect.pivot は正規化値(0〜1) なので
    ///   normalized = (pivotAbsY - rect.y) / rect.height  に変換する。
    /// スライス構造（フレーム分割・rect境界）は変更しない。
    /// </summary>
    static void ApplyAbsolutePivotY(string assetPath, float pivotAbsY)
    {
        var imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (imp == null) { Debug.LogWarning($"[PandaSpecial] 見つかりません: {assetPath}"); return; }

        var factory = new SpriteDataProviderFactories();
        factory.Init();
        var dp = factory.GetSpriteEditorDataProviderFromObject(imp);
        dp.InitSpriteEditorDataProvider();

        var rects = dp.GetSpriteRects();
        if (rects == null || rects.Length == 0)
        {
            Debug.LogWarning($"[PandaSpecial] スプライトレクトなし: {assetPath}"); return;
        }

        foreach (var r in rects)
        {
            float py    = r.rect.height > 0
                ? Mathf.Clamp01((pivotAbsY - r.rect.y) / r.rect.height)
                : 0.5f;
            r.pivot     = new Vector2(0.5f, py);
            r.alignment = SpriteAlignment.Custom;
        }

        dp.SetSpriteRects(rects);
        dp.Apply();
        (dp.targetObject as AssetImporter)?.SaveAndReimport();

        string nm = System.IO.Path.GetFileNameWithoutExtension(assetPath);
        Debug.Log($"[PandaSpecial] ピボット適用: {nm} ({rects.Length}フレーム, py≈{(pivotAbsY / rects[0].rect.height):F3})");
    }

    // -------------------------------------------------------
    //  PARRY / FEINT セットアップ
    //  Parry : ATTACK 2.png の 1,2,4,5 番目のコマ（1-indexed）
    //  Feint : ATTACK 1.png 全コマ
    // -------------------------------------------------------
    [MenuItem("Tools/Panda/PARRY・FEINT セットアップ")]
    public static void SetupParryFeint()
    {
        // 1. スプライトスライス不要（ATTACK 1・2・3 はすでにスライス済み）
        //    再スライスするとピボットが壊れるためスキップ
        AssetDatabase.Refresh();

        // 2. アニメクリップ作成
        //    Parry : ATTACK 1 の 1,2,4,5 番目コマ（1-indexed → 0-indexed: 0,1,3,4）
        var parryClip = BuildClipFromFrames("ATTACK 1", "P_Parry", loop: false,
                                            frameIndices: new[] { 0, 1, 3, 4 });
        //    Feint : ATTACK 3 の 1番目×1フレーム、2番目×3フレーム（長め表示）
        var feintClip = BuildClipFromFramesWithHold("ATTACK 3", "P_Feint", loop: false,
                                            frames: new[] { (0, 1), (1, 3) });
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 3. PandaController にステート追加
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(CTRL_PATH);
        if (ctrl == null)
        {
            Debug.LogError($"[PandaSpecial] Controller が見つかりません: {CTRL_PATH}");
            return;
        }
        AddParryFeintToController(ctrl, parryClip, feintClip);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("✅ Panda PARRY・FEINT セットアップ完了");
        EditorUtility.DisplayDialog("完了",
            "Panda に PARRY / FEINT を追加しました。\n\n" +
            "EnemyAI Inspector の [オプションアクション] で\n" +
            "  Can Parry をオン、Feint Trick Prob を 0 より大きく設定してください。\n\n" +
            "※ PARRY は ATTACK 1 の 1,2,4,5 コマ目\n" +
            "  FEINT は ATTACK 3 の 1,2 コマ目（2番目長め）を使用しています。",
            "OK");
    }

    // -------------------------------------------------------
    //  スプライトスライス（タイトスライス＋足元ピボット）
    // -------------------------------------------------------
    static void SliceAndFix(string assetPath)
    {
        var imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (imp == null) { Debug.LogWarning($"[PandaSpecial] 見つかりません: {assetPath}"); return; }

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
        if (rects.Length == 0) { Debug.LogWarning($"[PandaSpecial] フレーム未検出: {assetPath}"); return; }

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
        Debug.Log($"[PandaSpecial] スライス: {bn} ({rects.Length}フレーム)");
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
    //  アニメクリップ生成（フレームごとに表示時間を指定できる版）
    //  frames: (スプライトの 0-indexed 番号, 表示フレーム数) のペア配列
    //  例: new[] { (0, 1), (1, 3) } → 0番スプライトを1フレーム、1番を3フレーム
    // -------------------------------------------------------
    static AnimationClip BuildClipFromFramesWithHold(string pngName, string clipName, bool loop,
                                                     (int idx, int hold)[] frames)
    {
        string path = $"{SPRITE_BASE}/{pngName}.png";
        var allSprites = AssetDatabase.LoadAllAssetsAtPath(path)
            .OfType<Sprite>()
            .OrderBy(s => { int i = s.name.LastIndexOf('_'); return i >= 0 && int.TryParse(s.name[(i+1)..], out int n) ? n : 0; })
            .ToArray();

        if (allSprites.Length == 0)
        {
            Debug.LogError($"[PandaSpecial] スプライトなし: {path}");
            return null;
        }

        var keys = new List<ObjectReferenceKeyframe>();
        float t = 0f;
        foreach (var (idx, hold) in frames)
        {
            if (idx >= allSprites.Length)
            {
                Debug.LogWarning($"[PandaSpecial] {pngName}: フレーム {idx} は範囲外（総フレーム数={allSprites.Length}）。スキップします。");
                continue;
            }
            for (int h = 0; h < hold; h++)
            {
                keys.Add(new ObjectReferenceKeyframe { time = t, value = allSprites[idx] });
                t += 1f / FPS;
            }
        }

        if (keys.Count == 0)
        {
            Debug.LogError($"[PandaSpecial] 有効なキーフレームがありません: {clipName}");
            return null;
        }

        var clip     = new AnimationClip { frameRate = FPS, name = clipName };
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = loop;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        clip.wrapMode = loop ? WrapMode.Loop : WrapMode.ClampForever;

        var binding = EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite");
        AnimationUtility.SetObjectReferenceCurve(clip, binding, keys.ToArray());

        string savePath = $"{OUT_PATH}/{clipName}.anim";
        AssetDatabase.DeleteAsset(savePath);
        AssetDatabase.CreateAsset(clip, savePath);
        Debug.Log($"[PandaSpecial] クリップ: {savePath} ({keys.Count}フレーム)");
        return AssetDatabase.LoadAssetAtPath<AnimationClip>(savePath);
    }

    // -------------------------------------------------------
    //  アニメクリップ生成（特定フレームのみ抜き出し版）
    //  frameIndices: 使用するスプライトの 0-indexed 番号リスト
    // -------------------------------------------------------
    static AnimationClip BuildClipFromFrames(string pngName, string clipName, bool loop, int[] frameIndices)
    {
        string path = $"{SPRITE_BASE}/{pngName}.png";
        var allSprites = AssetDatabase.LoadAllAssetsAtPath(path)
            .OfType<Sprite>()
            .OrderBy(s => { int i = s.name.LastIndexOf('_'); return i >= 0 && int.TryParse(s.name[(i+1)..], out int n) ? n : 0; })
            .ToArray();

        if (allSprites.Length == 0)
        {
            Debug.LogError($"[PandaSpecial] スプライトなし: {path}");
            return null;
        }

        // 指定インデックスのスプライトのみ抽出（範囲外はスキップ）
        var selected = new List<Sprite>();
        foreach (int idx in frameIndices)
        {
            if (idx < allSprites.Length)
                selected.Add(allSprites[idx]);
            else
                Debug.LogWarning($"[PandaSpecial] {pngName}: フレーム {idx} は範囲外（総フレーム数={allSprites.Length}）。スキップします。");
        }

        if (selected.Count == 0)
        {
            Debug.LogError($"[PandaSpecial] 有効なフレームがありません: {pngName}");
            return null;
        }

        var clip     = new AnimationClip { frameRate = FPS, name = clipName };
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = loop;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        clip.wrapMode = loop ? WrapMode.Loop : WrapMode.ClampForever;

        var keys = new ObjectReferenceKeyframe[selected.Count];
        for (int i = 0; i < selected.Count; i++)
            keys[i] = new ObjectReferenceKeyframe { time = i / FPS, value = selected[i] };

        var binding = EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite");
        AnimationUtility.SetObjectReferenceCurve(clip, binding, keys);

        string savePath = $"{OUT_PATH}/{clipName}.anim";
        AssetDatabase.DeleteAsset(savePath);
        AssetDatabase.CreateAsset(clip, savePath);
        Debug.Log($"[PandaSpecial] クリップ: {savePath} ({selected.Count}フレーム, 使用インデックス: [{string.Join(",", frameIndices)}])");
        return AssetDatabase.LoadAssetAtPath<AnimationClip>(savePath);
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
            Debug.LogError($"[PandaSpecial] スプライトなし: {path}");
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
        Debug.Log($"[PandaSpecial] クリップ: {savePath} ({sprites.Length}フレーム)");
        return AssetDatabase.LoadAssetAtPath<AnimationClip>(savePath);
    }

    // -------------------------------------------------------
    //  PandaController に Dash・DashAttack ステートを追加
    // -------------------------------------------------------
    static void AddToController(AnimatorController ctrl,
        AnimationClip dashClip, AnimationClip dashAtkClip)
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

        // Idle ステートを検索
        AnimatorState idleState = null;
        foreach (var cs in sm.states)
            if (cs.state.name == "Idle") { idleState = cs.state; break; }

        // ステート追加ヘルパー
        void AddState(string name, AnimationClip clip, string trigger, Vector3 pos)
        {
            if (sm.states.Any(s => s.state.name == name))
            {
                Debug.Log($"[PandaSpecial] {name} は既存のためスキップ"); return;
            }
            if (clip == null) { Debug.LogWarning($"[PandaSpecial] クリップ null: {name}"); return; }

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
            Debug.Log($"[PandaSpecial] ステート追加: {name}");
        }

        AddState("Dash",       dashClip,    "Dash",       new Vector3(480, 490));
        AddState("DashAttack", dashAtkClip, "DashAttack", new Vector3(680, 490));

        EditorUtility.SetDirty(ctrl);
    }

    // -------------------------------------------------------
    //  PandaController に Parry・Feint ステートを追加
    // -------------------------------------------------------
    static void AddParryFeintToController(AnimatorController ctrl,
        AnimationClip parryClip, AnimationClip feintClip)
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
        AddTrigger("Parry");
        AddTrigger("Feint");

        // Idle ステートを検索
        AnimatorState idleState = null;
        foreach (var cs in sm.states)
            if (cs.state.name == "Idle") { idleState = cs.state; break; }

        // ステート追加ヘルパー（speed: ステート再生速度）
        void AddState(string name, AnimationClip clip, string trigger, Vector3 pos, float speed = 1.5f)
        {
            if (sm.states.Any(s => s.state.name == name))
            {
                Debug.Log($"[PandaSpecial] {name} は既存のためスキップ"); return;
            }
            if (clip == null) { Debug.LogWarning($"[PandaSpecial] クリップ null: {name}"); return; }

            var s = sm.AddState(name, pos);
            s.motion = clip;
            s.speed  = speed;                // 高速再生（パリィ・フェイントは素早く）
            s.writeDefaultValues = true;

            // AnyState → このステートへ（割り込み可能）
            var t1 = sm.AddAnyStateTransition(s);
            t1.AddCondition(AnimatorConditionMode.If, 0, trigger);
            t1.duration = 0f; t1.hasExitTime = false; t1.canTransitionToSelf = false;

            // このステート → Idle（再生終了後）
            if (idleState != null)
            {
                var t2 = s.AddTransition(idleState);
                t2.hasExitTime = true; t2.exitTime = 0.9f; t2.duration = 0.05f;
            }
            Debug.Log($"[PandaSpecial] ステート追加: {name} (speed={speed})");
        }

        AddState("Parry", parryClip, "Parry", new Vector3(480, 650), speed: 1.8f);
        AddState("Feint", feintClip, "Feint", new Vector3(680, 650), speed: 1.6f);

        EditorUtility.SetDirty(ctrl);
    }
}
