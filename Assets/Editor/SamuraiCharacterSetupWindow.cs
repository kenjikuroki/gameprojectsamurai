using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.U2D.Sprites;
using UnityEngine;

/// <summary>
/// 汎用 侍キャラクター セットアップウィンドウ
/// Tools > Samurai Character Setup から開く。
///
/// 【使い方】
///  1. キャラ名・スプライトフォルダ・出力フォルダ・コントローラーを設定
///  2. 「パリィ」「フェイント」「ピボット修正」などのボタンを押すだけ
///  3. Override Controller を使うキャラは "Override Controller" にアサイン
/// </summary>
public class SamuraiCharacterSetupWindow : EditorWindow
{
    // ---- 設定値（EditorPrefs に保存） ----
    string charName   = "S3";
    string spriteBase = "Assets/Samurai/Samurai #3 2D Pixel Art v1.2/Samurai #3 2D Pixel Art v1.2/Samurai #3 2D Pixel Art v1.2/Sprites";
    string outPath    = "Assets/Animations/Samurai3";
    string ctrlPath   = "Assets/Animations/Samurai3/PandaController.controller";
    string overridePath = "Assets/Animations/Samurai3/Samurai3Ctrl.overrideController";
    float  fps        = 12f;

    // パリィ・フェイント フレーム設定
    string parrySourcePng = "ATTACK 1";   // 例: "ATTACK 1", "ATTACK 2"
    int parryFrame1 = 1;
    int parryFrame2 = 2;
    int parryFrame3 = 5;

    string feintSourcePng = "ATTACK 1";  // 例: "ATTACK 1", "ATTACK 2"
    int feintHoldFrames = 3;  // 2コマ目を何コマ保持するか

    // ピボット修正：除外スプライト
    string pivotSkipList = "IDLE,RUN";

    Vector2 scroll;

    // ---- メニュー ----
    [MenuItem("Tools/Samurai Character Setup")]
    public static void Open()
    {
        var w = GetWindow<SamuraiCharacterSetupWindow>("Samurai Setup");
        w.minSize = new Vector2(480, 520);
        w.LoadPrefs();
        w.Show();
    }

    // =========================================================
    //  GUI
    // =========================================================
    void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);

        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("■ キャラクター設定", EditorStyles.boldLabel);

        charName    = TextField("キャラ名プレフィックス（例 S3）", charName);
        spriteBase  = TextField("スプライトフォルダ", spriteBase);
        outPath     = TextField("出力フォルダ", outPath);

        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Animator Controller（どちらか一方でOK）", EditorStyles.miniBoldLabel);
        ctrlPath     = TextField("  Base Controller パス", ctrlPath);
        overridePath = TextField("  Override Controller パス", overridePath);
        fps          = EditorGUILayout.FloatField("FPS", fps);

        // ---- パリィ設定 ----
        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("■ パリィアニメ", EditorStyles.boldLabel);
        parrySourcePng = TextField("  ソースPNG（例: ATTACK 1, ATTACK 2）", parrySourcePng);
        parryFrame1 = EditorGUILayout.IntField("  フレーム1（1始まり）", parryFrame1);
        parryFrame2 = EditorGUILayout.IntField("  フレーム2（1始まり）", parryFrame2);
        parryFrame3 = EditorGUILayout.IntField("  フレーム3（1始まり）", parryFrame3);

        // ---- フェイント設定 ----
        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("■ フェイントアニメ", EditorStyles.boldLabel);
        feintSourcePng  = TextField("  ソースPNG（例: ATTACK 1, ATTACK 2）", feintSourcePng);
        feintHoldFrames = EditorGUILayout.IntField("  2コマ目の保持フレーム数", feintHoldFrames);

        // ---- ピボット設定 ----
        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("■ ピボット修正", EditorStyles.boldLabel);
        pivotSkipList = TextField("  修正スキップ（カンマ区切り）", pivotSkipList);
        EditorGUILayout.HelpBox("IDLE.png を基準にして、スキップリスト以外のすべての PNG を修正します。", MessageType.Info);

        // ---- ボタン群 ----
        EditorGUILayout.Space(12);
        EditorGUILayout.LabelField("■ セットアップ実行", EditorStyles.boldLabel);

        if (GUILayout.Button("パリィアニメ 作成 + コントローラーに設定", GUILayout.Height(32)))
        {
            SavePrefs();
            RunParry();
        }
        if (GUILayout.Button("フェイントアニメ 作成 + コントローラーに設定", GUILayout.Height(32)))
        {
            SavePrefs();
            RunFeint();
        }
        EditorGUILayout.Space(4);
        if (GUILayout.Button("ピボット修正（IDLE 基準で全スプライト統一）", GUILayout.Height(32)))
        {
            SavePrefs();
            RunPivotRepair();
        }
        EditorGUILayout.Space(4);
        if (GUILayout.Button("ピボットを Center に統一（BottomCenter → Center）", GUILayout.Height(32)))
        {
            SavePrefs();
            RunSetPivotToCenter();
        }
        EditorGUILayout.Space(4);
        if (GUILayout.Button("★ 全部まとめて実行（パリィ＋フェイント＋ピボット）", GUILayout.Height(40)))
        {
            SavePrefs();
            RunParry();
            RunFeint();
            RunPivotRepair();
        }

        EditorGUILayout.Space(8);
        EditorGUILayout.HelpBox(
            "Override Controller を使っているキャラ（Samurai3 など）は\n" +
            "Override Controller パスを設定してください。\n" +
            "Base Controller だけのキャラは Base Controller パスのみでOKです。",
            MessageType.None);

        EditorGUILayout.EndScrollView();
    }

    // =========================================================
    //  パリィアニメ作成
    // =========================================================
    void RunParry()
    {
        var sprites = LoadSprites(parrySourcePng);
        if (sprites == null) return;

        int[] indices = { parryFrame1 - 1, parryFrame2 - 1, parryFrame3 - 1 };
        var selected = indices
            .Where(i => i >= 0 && i < sprites.Length)
            .Select(i => sprites[i])
            .ToArray();

        if (selected.Length == 0)
        {
            EditorUtility.DisplayDialog("エラー", "指定フレームが範囲外です。フレーム数を確認してください。", "OK");
            return;
        }

        string clipName = $"{charName}_Parry";
        var clip = BuildClipFromSprites(selected, clipName, loop: false);
        if (clip == null) return;

        AssignToController(clipName, clip);

        EditorUtility.DisplayDialog("完了",
            $"{clipName}.anim を作成しました。\n場所: {outPath}/{clipName}.anim\n\n" +
            $"使用フレーム: {string.Join(", ", selected.Select(s => s.name))}", "OK");
    }

    // =========================================================
    //  フェイントアニメ作成
    // =========================================================
    void RunFeint()
    {
        var sprites = LoadSprites(feintSourcePng);
        if (sprites == null) return;

        if (sprites.Length < 2)
        {
            EditorUtility.DisplayDialog("エラー", "ATTACK 1 のスプライトが2枚未満です。", "OK");
            return;
        }

        var sp0 = sprites[0];
        var sp1 = sprites[1];

        // 1コマ目 × 1 + 2コマ目 × feintHoldFrames
        var keyList = new List<ObjectReferenceKeyframe>();
        keyList.Add(new ObjectReferenceKeyframe { time = 0f / fps, value = sp0 });
        for (int i = 0; i < feintHoldFrames; i++)
            keyList.Add(new ObjectReferenceKeyframe { time = (1f + i) / fps, value = sp1 });

        string clipName = $"{charName}_Feint";
        var clip = new AnimationClip { frameRate = fps, name = clipName };
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = false;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        clip.wrapMode = WrapMode.ClampForever;

        AnimationUtility.SetObjectReferenceCurve(
            clip,
            EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite"),
            keyList.ToArray());

        EnsureFolder(outPath);
        string savePath = $"{outPath}/{clipName}.anim";
        AssetDatabase.DeleteAsset(savePath);
        AssetDatabase.CreateAsset(clip, savePath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(savePath);

        AssignToController(clipName, clip);

        EditorUtility.DisplayDialog("完了",
            $"{clipName}.anim を作成しました。\n場所: {savePath}\n\n" +
            $"{sp0.name} × 1コマ → {sp1.name} × {feintHoldFrames}コマ", "OK");
    }

    // =========================================================
    //  ピボット修正
    // =========================================================
    void RunPivotRepair()
    {
        string refPath = FindPng("IDLE");
        if (refPath == null)
        {
            EditorUtility.DisplayDialog("エラー", $"IDLE.png が見つかりません:\n{spriteBase}", "OK");
            return;
        }

        var refSprites = AssetDatabase.LoadAllAssetsAtPath(refPath).OfType<Sprite>().ToArray();
        if (refSprites.Length == 0)
        {
            EditorUtility.DisplayDialog("エラー", "IDLE.png にスプライトがありません。スライスされているか確認してください。", "OK");
            return;
        }

        float pivotAbsY = refSprites[0].rect.y + refSprites[0].pivot.y;
        Debug.Log($"[SamuraiSetup] 基準 pivot abs Y = {pivotAbsY:F2}px");

        var skipSet = new HashSet<string>(
            pivotSkipList.Split(',').Select(s => s.Trim().ToUpperInvariant()));

        // spriteBase 内の PNG を全列挙
        var guids = AssetDatabase.FindAssets("t:Texture2D", new[] { spriteBase });
        int fixedCount = 0, skippedCount = 0;

        foreach (var guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            string fileNameUpper = System.IO.Path.GetFileNameWithoutExtension(path).ToUpperInvariant();
            if (skipSet.Contains(fileNameUpper)) { skippedCount++; continue; }

            ApplyAbsolutePivotY(path, pivotAbsY);
            fixedCount++;
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        EditorUtility.DisplayDialog("完了",
            $"ピボット修正完了\n修正: {fixedCount} シート / スキップ: {skippedCount} シート\n基準 foot Y = {pivotAbsY:F2}px", "OK");
    }

    // =========================================================
    //  ピボットを Center に統一
    // =========================================================
    void RunSetPivotToCenter()
    {
        var guids = AssetDatabase.FindAssets("t:Texture2D", new[] { spriteBase });
        if (guids.Length == 0)
        {
            EditorUtility.DisplayDialog("エラー", $"スプライトが見つかりません:\n{spriteBase}", "OK");
            return;
        }

        int fixedCount = 0, skippedCount = 0;

        foreach (var guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) { skippedCount++; continue; }

            var factory = new SpriteDataProviderFactories();
            factory.Init();
            var dp = factory.GetSpriteEditorDataProviderFromObject(imp);
            dp.InitSpriteEditorDataProvider();

            var rects = dp.GetSpriteRects();
            if (rects == null || rects.Length == 0) { skippedCount++; continue; }

            bool changed = false;
            foreach (var r in rects)
            {
                // pivot.y が 0（BottomCenter）またはそれに近いものをすべて Center に変更
                r.pivot     = new Vector2(0.5f, 0.5f);
                r.alignment = SpriteAlignment.Center;
                changed = true;
            }

            if (changed)
            {
                dp.SetSpriteRects(rects);
                dp.Apply();
                (dp.targetObject as AssetImporter)?.SaveAndReimport();
                fixedCount++;
                Debug.Log($"[SamuraiSetup] Center に変更: {System.IO.Path.GetFileNameWithoutExtension(path)}");
            }
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        EditorUtility.DisplayDialog("完了",
            $"ピボットを Center に変更しました。\n修正: {fixedCount} シート / スキップ: {skippedCount} シート", "OK");
    }

    // =========================================================
    //  コントローラーへのアサイン
    // =========================================================
    void AssignToController(string clipBaseName, AnimationClip clip)
    {
        // Override Controller が指定されていればそちらを優先
        if (!string.IsNullOrEmpty(overridePath))
        {
            var ov = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(overridePath);
            if (ov != null)
            {
                AssignToOverride(ov, clipBaseName, clip);
                return;
            }
        }

        // Base Controller に直接追加
        if (!string.IsNullOrEmpty(ctrlPath))
        {
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ctrlPath);
            if (ctrl != null)
            {
                AssignToBaseController(ctrl, clipBaseName, clip);
                return;
            }
        }

        Debug.LogWarning($"[SamuraiSetup] コントローラーが見つかりません。手動でアサインしてください: {clip.name}");
    }

    void AssignToOverride(AnimatorOverrideController ov, string clipBaseName, AnimationClip newClip)
    {
        // Override Controller の上書きリストを取得
        var overrides = new List<KeyValuePair<AnimationClip, AnimationClip>>();
        ov.GetOverrides(overrides);

        // ベースクリップ名が clipBaseName（S2_Parry など）のものを探す
        // 見つからなければ、ベースコントローラーのステート名から推測
        bool found = false;
        for (int i = 0; i < overrides.Count; i++)
        {
            var baseClip = overrides[i].Key;
            if (baseClip == null) continue;

            // ステート名（例: S2_Parry）の末尾部分（Parry）が一致するか確認
            string baseSuffix = GetSuffix(baseClip.name);   // "Parry" or "Feint"
            string newSuffix  = GetSuffix(newClip.name);    // "Parry" or "Feint"

            if (baseSuffix == newSuffix)
            {
                overrides[i] = new KeyValuePair<AnimationClip, AnimationClip>(baseClip, newClip);
                found = true;
                Debug.Log($"[SamuraiSetup] Override: {baseClip.name} → {newClip.name}");
                break;
            }
        }

        if (!found)
        {
            Debug.LogWarning($"[SamuraiSetup] Override Controller に対応するベースクリップが見つかりませんでした: {newClip.name}\n手動でアサインしてください。");
        }

        ov.ApplyOverrides(overrides);
        EditorUtility.SetDirty(ov);
        AssetDatabase.SaveAssets();
    }

    void AssignToBaseController(AnimatorController ctrl, string clipBaseName, AnimationClip clip)
    {
        // ステート名としてサフィックス（Parry / Feint）を使う
        string suffix = GetSuffix(clip.name); // "Parry" or "Feint"

        foreach (var w in Resources.FindObjectsOfTypeAll<EditorWindow>())
            if (w.GetType().Name == "AnimatorControllerTool") w.Close();

        var sm = ctrl.layers[0].stateMachine;

        // 既存ステートを探して上書き
        var existing = sm.states.FirstOrDefault(s =>
            s.state.name == suffix ||
            s.state.name == clipBaseName ||
            s.state.name.ToUpperInvariant().Contains(suffix.ToUpperInvariant()));

        if (existing.state != null)
        {
            existing.state.motion = clip;
            Debug.Log($"[SamuraiSetup] Base Controller ステート上書き: {existing.state.name} → {clip.name}");
        }
        else
        {
            // ステートがなければ新規作成
            var newState = sm.AddState(suffix, new Vector3(680, 600));
            newState.motion = clip;
            newState.writeDefaultValues = true;

            if (!ctrl.parameters.Any(p => p.name == suffix))
                ctrl.AddParameter(suffix, AnimatorControllerParameterType.Trigger);

            var t = sm.AddAnyStateTransition(newState);
            t.AddCondition(AnimatorConditionMode.If, 0, suffix);
            t.duration = 0f; t.hasExitTime = false; t.canTransitionToSelf = false;

            // Idle へ戻る
            var idleState = sm.states.FirstOrDefault(s => s.state.name == "Idle").state;
            if (idleState != null)
            {
                var t2 = newState.AddTransition(idleState);
                t2.hasExitTime = true; t2.exitTime = 0.95f; t2.duration = 0f;
            }

            Debug.Log($"[SamuraiSetup] Base Controller に新規ステート追加: {suffix}");
        }

        EditorUtility.SetDirty(ctrl);
        AssetDatabase.SaveAssets();
    }

    // =========================================================
    //  共通ヘルパー
    // =========================================================

    /// <summary>指定スプライトシートを読み込む（スペースあり・なし両対応）</summary>
    Sprite[] LoadSprites(string pngBaseName)
    {
        // スペースあり・なし・大文字小文字の組み合わせを試す
        string nameNoSpace = pngBaseName.Replace(" ", "");
        string[] candidates = {
            $"{spriteBase}/{pngBaseName}.png",
            $"{spriteBase}/{nameNoSpace}.png",
        };

        foreach (var p in candidates)
        {
            var sprites = AssetDatabase.LoadAllAssetsAtPath(p)
                .OfType<Sprite>()
                .OrderBy(s =>
                {
                    int i = s.name.LastIndexOf('_');
                    return i >= 0 && int.TryParse(s.name[(i + 1)..], out int n) ? n : 0;
                })
                .ToArray();
            if (sprites.Length > 0) return sprites;
        }

        EditorUtility.DisplayDialog("エラー",
            $"{pngBaseName}.png が見つかりません:\n{spriteBase}\n\nスライス済みか確認してください。", "OK");
        return null;
    }

    AnimationClip BuildClipFromSprites(Sprite[] sprites, string clipName, bool loop)
    {
        var clip = new AnimationClip { frameRate = fps, name = clipName };
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = loop;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        clip.wrapMode = loop ? WrapMode.Loop : WrapMode.ClampForever;

        var keys = new ObjectReferenceKeyframe[sprites.Length];
        for (int i = 0; i < sprites.Length; i++)
            keys[i] = new ObjectReferenceKeyframe { time = i / fps, value = sprites[i] };

        AnimationUtility.SetObjectReferenceCurve(
            clip,
            EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite"),
            keys);

        EnsureFolder(outPath);
        string savePath = $"{outPath}/{clipName}.anim";
        AssetDatabase.DeleteAsset(savePath);
        AssetDatabase.CreateAsset(clip, savePath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        return AssetDatabase.LoadAssetAtPath<AnimationClip>(savePath);
    }

    void ApplyAbsolutePivotY(string assetPath, float pivotAbsY)
    {
        var imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (imp == null) return;

        var factory = new SpriteDataProviderFactories();
        factory.Init();
        var dp = factory.GetSpriteEditorDataProviderFromObject(imp);
        dp.InitSpriteEditorDataProvider();

        var rects = dp.GetSpriteRects();
        if (rects == null || rects.Length == 0) return;

        foreach (var r in rects)
        {
            float py = r.rect.height > 0
                ? Mathf.Clamp01((pivotAbsY - r.rect.y) / r.rect.height)
                : 0.5f;
            r.pivot     = new Vector2(0.5f, py);
            r.alignment = SpriteAlignment.Custom;
        }

        dp.SetSpriteRects(rects);
        dp.Apply();
        (dp.targetObject as AssetImporter)?.SaveAndReimport();
        Debug.Log($"[SamuraiSetup] ピボット修正: {System.IO.Path.GetFileNameWithoutExtension(assetPath)} ({rects.Length}コマ)");
    }

    string FindPng(string baseName)
    {
        string direct = $"{spriteBase}/{baseName}.png";
        if (AssetDatabase.LoadAssetAtPath<Texture2D>(direct) != null) return direct;

        // 大文字小文字違いを検索
        var guids = AssetDatabase.FindAssets($"{baseName} t:Texture2D", new[] { spriteBase });
        if (guids.Length > 0) return AssetDatabase.GUIDToAssetPath(guids[0]);
        return null;
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        string folder = System.IO.Path.GetFileName(path);
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, folder);
    }

    /// <summary>
    /// クリップ名からサフィックスを取得。
    /// "S2_Parry" → "Parry", "S3_Feint" → "Feint"
    /// アンダースコアがなければそのまま返す。
    /// </summary>
    static string GetSuffix(string clipName)
    {
        int idx = clipName.IndexOf('_');
        return idx >= 0 && idx < clipName.Length - 1
            ? clipName[(idx + 1)..]
            : clipName;
    }

    static string TextField(string label, string value)
        => EditorGUILayout.TextField(label, value);

    // =========================================================
    //  EditorPrefs 保存・読み込み
    // =========================================================
    const string PrefKey = "SamuraiCharSetup_";

    void SavePrefs()
    {
        EditorPrefs.SetString(PrefKey + "charName",     charName);
        EditorPrefs.SetString(PrefKey + "spriteBase",   spriteBase);
        EditorPrefs.SetString(PrefKey + "outPath",      outPath);
        EditorPrefs.SetString(PrefKey + "ctrlPath",     ctrlPath);
        EditorPrefs.SetString(PrefKey + "overridePath", overridePath);
        EditorPrefs.SetFloat (PrefKey + "fps",          fps);
        EditorPrefs.SetString(PrefKey + "parryPng",     parrySourcePng);
        EditorPrefs.SetInt   (PrefKey + "parryF1",      parryFrame1);
        EditorPrefs.SetInt   (PrefKey + "parryF2",      parryFrame2);
        EditorPrefs.SetInt   (PrefKey + "parryF3",      parryFrame3);
        EditorPrefs.SetString(PrefKey + "feintPng",     feintSourcePng);
        EditorPrefs.SetInt   (PrefKey + "feintHold",    feintHoldFrames);
        EditorPrefs.SetString(PrefKey + "skipList",     pivotSkipList);
    }

    void LoadPrefs()
    {
        charName        = EditorPrefs.GetString(PrefKey + "charName",     charName);
        spriteBase      = EditorPrefs.GetString(PrefKey + "spriteBase",   spriteBase);
        outPath         = EditorPrefs.GetString(PrefKey + "outPath",      outPath);
        ctrlPath        = EditorPrefs.GetString(PrefKey + "ctrlPath",     ctrlPath);
        overridePath    = EditorPrefs.GetString(PrefKey + "overridePath", overridePath);
        fps             = EditorPrefs.GetFloat (PrefKey + "fps",          fps);
        parrySourcePng  = EditorPrefs.GetString(PrefKey + "parryPng",     parrySourcePng);
        parryFrame1     = EditorPrefs.GetInt   (PrefKey + "parryF1",      parryFrame1);
        parryFrame2     = EditorPrefs.GetInt   (PrefKey + "parryF2",      parryFrame2);
        parryFrame3     = EditorPrefs.GetInt   (PrefKey + "parryF3",      parryFrame3);
        feintSourcePng  = EditorPrefs.GetString(PrefKey + "feintPng",     feintSourcePng);
        feintHoldFrames = EditorPrefs.GetInt   (PrefKey + "feintHold",    feintHoldFrames);
        pivotSkipList   = EditorPrefs.GetString(PrefKey + "skipList",     pivotSkipList);
    }
}
