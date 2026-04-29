using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.U2D.Sprites;
using UnityEngine;

/// <summary>
/// Samurai Archer 3色（BLUE / RED / GREEN）セットアップ
/// Tools > Samurai > Samurai Archer (3色) セットアップ から実行
/// </summary>
public class SamuraiArcherColorSetup
{
    const string SPRITE_ROOT = "Assets/Samurai/Samurai Archer 2D Pixel Art/Samurai Archer 2D Pixel Art/Sprites";
    const float  FPS         = 12f;
    const float  PPU         = 100f;

    // 色ごとの設定
    static readonly (string folder, string prefix, string outPath, string prefabName)[] VARIANTS =
    {
        ("BLUE",  "AB", "Assets/Animations/ABlue",  "ABlueEnemy"),
        ("RED",   "AR", "Assets/Animations/ARed",   "ARedEnemy"),
        ("GREEN", "AG", "Assets/Animations/AGreen", "AGreenEnemy"),
    };

    // スプライト → クリップ名 対応（loop フラグ付き）
    static readonly (string png, string suffix, bool loop)[] CLIP_DEFS =
    {
        ("IDLE",           "Idle",    true),
        ("RUN",            "Run",     true),
        ("BLOCK",          "Guard",   true),
        ("ATTACK",         "Attack1", false),
        ("SPECIAL ATTACK", "Attack2", false),
        ("SPECIAL ATTACK", "Attack3", false),   // Attack3 は SPECIAL ATTACK 代替
        ("HURT",           "Hurt",    false),
        ("DEATH",          "Dead",    false),
        ("DASH",           "Dash",    false),
    };

    // =========================================================
    //  メインエントリ
    // =========================================================
    [MenuItem("Tools/Samurai/Samurai Archer (3色) セットアップ（スライス＋アニメ＋Controller＋Prefab）")]
    public static void SetupAll()
    {
        // フォルダ作成
        EnsureFolder("Assets/Animations");
        foreach (var v in VARIANTS) EnsureFolder(v.outPath);

        // 1. 全色スプライトスライス
        foreach (var v in VARIANTS)
            SliceAll($"{SPRITE_ROOT}/{v.folder}");
        AssetDatabase.Refresh();

        // 2. クリップ作成
        var clipsByVariant = new Dictionary<string, Dictionary<string, AnimationClip>>();
        foreach (var v in VARIANTS)
        {
            var clips = new Dictionary<string, AnimationClip>();
            foreach (var (png, suffix, loop) in CLIP_DEFS)
            {
                string clipName = $"{v.prefix}_{suffix}";
                if (clips.ContainsKey(clipName)) continue;   // Attack3 は Attack2 と同じクリップ
                var clip = BuildClip($"{SPRITE_ROOT}/{v.folder}/{png}.png", clipName, v.outPath, loop);
                if (clip != null) clips[clipName] = clip;
            }
            clipsByVariant[v.folder] = clips;
        }
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 3. BLUE をベースコントローラーとして作成
        var blueClips  = clipsByVariant["BLUE"];
        var blueVariant = VARIANTS[0];
        var baseCtrl   = MakeController(blueClips, blueVariant.prefix, blueVariant.outPath);

        // 4. RED / GREEN は Override Controller
        foreach (var v in VARIANTS.Skip(1))
        {
            var clips = clipsByVariant[v.folder];
            MakeOverrideController(baseCtrl, blueClips, clips, v.prefix, v.outPath);
        }

        // 5. プレハブ作成（各色）
        foreach (var v in VARIANTS)
        {
            var clips = clipsByVariant[v.folder];
            RuntimeAnimatorController ctrl = v.folder == "BLUE"
                ? baseCtrl
                : AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>($"{v.outPath}/{v.prefix}_Controller.overrideController");
            MakePrefab(ctrl, clips, v.prefix, v.outPath, v.prefabName);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        EditorUtility.DisplayDialog("完了",
            "Samurai Archer 3色セットアップ完了！\n\n" +
            "Assets/Animations/ABlue\n" +
            "Assets/Animations/ARed\n" +
            "Assets/Animations/AGreen\n\n" +
            "各Prefabをシーンに配置してEnemyAIを設定してください。", "OK");
        Debug.Log("✅ Samurai Archer 3色セットアップ完了");
    }

    // =========================================================
    //  スプライトスライス（タイトスライス）
    // =========================================================
    [MenuItem("Tools/Samurai/Samurai Archer (3色) スプライトスライスのみ")]
    public static void SliceAllOnly()
    {
        foreach (var v in VARIANTS)
            SliceAll($"{SPRITE_ROOT}/{v.folder}");
        AssetDatabase.Refresh();
        EditorUtility.DisplayDialog("完了", "3色スプライトスライス完了", "OK");
    }

    static void SliceAll(string folderPath)
    {
        var guids = AssetDatabase.FindAssets("t:Texture2D", new[] { folderPath });
        foreach (var guid in guids)
            SliceSprite(AssetDatabase.GUIDToAssetPath(guid));
    }

    static void SliceSprite(string assetPath)
    {
        var imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (imp == null) return;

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

        string bn     = System.IO.Path.GetFileNameWithoutExtension(assetPath);
        var    pixels = tex.GetPixels32();
        int    w = tex.width, h = tex.height;

        // タイトスライス：空白列検出
        var emptyCol = new bool[w];
        for (int x = 0; x < w; x++)
        {
            bool all = true;
            for (int y = 0; y < h; y++) if (pixels[y * w + x].a > 10) { all = false; break; }
            emptyCol[x] = all;
        }

        var groups = new List<(int x0, int x1)>();
        bool inF = false; int fStart = 0;
        for (int x = 0; x < w; x++)
        {
            if (!emptyCol[x] && !inF) { inF = true; fStart = x; }
            else if (emptyCol[x] && inF) { inF = false; groups.Add((fStart, x - 1)); }
        }
        if (inF) groups.Add((fStart, w - 1));

        if (groups.Count == 0) { Debug.LogWarning($"[Archer] フレーム未検出: {assetPath}"); return; }

        // フレーム高さを基準にグループ内を等分割
        var frames = new List<Rect>();
        foreach (var (x0, x1) in groups)
        {
            int gw    = x1 - x0 + 1;
            int fSize = h;
            int cnt   = Mathf.Max(1, Mathf.RoundToInt((float)gw / fSize));
            int fw    = gw / cnt;
            for (int i = 0; i < cnt; i++)
                frames.Add(new Rect(x0 + i * fw, 0, fw, h));
        }

        // 足元ピボット Y を IDLE 基準で決める（なければ 0）
        float pivotY = 0f;
        string idlePath = System.IO.Path.GetDirectoryName(assetPath).Replace('\\', '/') + "/IDLE.png";
        if (assetPath != idlePath)
        {
            var idleSprites = AssetDatabase.LoadAllAssetsAtPath(idlePath).OfType<Sprite>().ToArray();
            if (idleSprites.Length > 0)
                pivotY = (idleSprites[0].rect.y + idleSprites[0].pivot.y - 0f) / h;
        }

        var factory = new SpriteDataProviderFactories();
        factory.Init();
        var dp = factory.GetSpriteEditorDataProviderFromObject(imp);
        dp.InitSpriteEditorDataProvider();

        var rects = new SpriteRect[frames.Count];
        for (int i = 0; i < frames.Count; i++)
            rects[i] = new SpriteRect
            {
                name      = $"{bn}_{i}",
                rect      = frames[i],
                pivot     = new Vector2(0.5f, pivotY),
                alignment = SpriteAlignment.Custom,
            };

        dp.SetSpriteRects(rects);
        dp.Apply();
        (dp.targetObject as AssetImporter)?.SaveAndReimport();
        Debug.Log($"[Archer] スライス: {bn} ({frames.Count}フレーム)");
    }

    // =========================================================
    //  アニメクリップ生成
    // =========================================================
    static AnimationClip BuildClip(string texPath, string clipName, string outPath, bool loop)
    {
        var sprites = AssetDatabase.LoadAllAssetsAtPath(texPath)
            .OfType<Sprite>()
            .OrderBy(s => { int i = s.name.LastIndexOf('_'); return i >= 0 && int.TryParse(s.name[(i+1)..], out int n) ? n : 0; })
            .ToArray();

        if (sprites.Length == 0)
        {
            Debug.LogError($"[Archer] スプライトなし: {texPath}");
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

        AnimationUtility.SetObjectReferenceCurve(
            clip, EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite"), keys);

        string savePath = $"{outPath}/{clipName}.anim";
        AssetDatabase.DeleteAsset(savePath);
        AssetDatabase.CreateAsset(clip, savePath);
        return AssetDatabase.LoadAssetAtPath<AnimationClip>(savePath);
    }

    // =========================================================
    //  ベース AnimatorController 作成（BLUE）
    // =========================================================
    static AnimatorController MakeController(Dictionary<string, AnimationClip> clips, string prefix, string outPath)
    {
        foreach (var w in Resources.FindObjectsOfTypeAll<EditorWindow>())
            if (w.GetType().Name == "AnimatorControllerTool") w.Close();

        string ctrlPath = $"{outPath}/{prefix}_BaseController.controller";
        AssetDatabase.DeleteAsset(ctrlPath);
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ctrlPath);

        ctrl.AddParameter("Speed",        AnimatorControllerParameterType.Float);
        ctrl.AddParameter("RunSpeedMult", AnimatorControllerParameterType.Float);
        ctrl.AddParameter("AttackCombo",  AnimatorControllerParameterType.Int);
        ctrl.AddParameter("Guard",        AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("Hurt",         AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Dead",         AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("Dash",         AnimatorControllerParameterType.Trigger);

        var sm = ctrl.layers[0].stateMachine;

        AnimationClip C(string suffix) => clips.TryGetValue($"{prefix}_{suffix}", out var c) ? c : null;

        var sIdle  = St(sm, "Idle",    C("Idle"),    new Vector3(200,  50), true);
        var sRun   = St(sm, "Run",     C("Run"),     new Vector3(200, 160));
        var sGuard = St(sm, "Guard",   C("Guard"),   new Vector3(200, 270));
        var sAtk1  = St(sm, "Attack1", C("Attack1"), new Vector3(480,  50));
        var sAtk2  = St(sm, "Attack2", C("Attack2"), new Vector3(680,  50));
        var sAtk3  = St(sm, "Attack3", C("Attack3"), new Vector3(880,  50));
        var sHurt  = St(sm, "Hurt",    C("Hurt"),    new Vector3(480, 270));
        var sDead  = St(sm, "Dead",    C("Dead"),    new Vector3(480, 370));
        var sDash  = St(sm, "Dash",    C("Dash"),    new Vector3(480, 160));

        sRun.speedParameterActive = true;
        sRun.speedParameter       = "RunSpeedMult";

        // Idle ↔ Run
        Tr(sIdle, sRun,  "Speed", AnimatorConditionMode.Greater, 0.01f);
        Tr(sRun,  sIdle, "Speed", AnimatorConditionMode.Less,    0.01f);

        // Guard
        TrAny(sm, sGuard, "Guard", AnimatorConditionMode.If,    0);
        Tr(sGuard, sIdle,  "Guard", AnimatorConditionMode.IfNot, 0);

        // Attack combo
        TrAny(sm, sAtk1, "AttackCombo", AnimatorConditionMode.Equals, 1);
        Tr(sAtk1, sAtk2, "AttackCombo", AnimatorConditionMode.Equals, 2);
        Tr(sAtk2, sAtk3, "AttackCombo", AnimatorConditionMode.Equals, 3);
        Tr(sAtk1, sIdle, "AttackCombo", AnimatorConditionMode.Equals, 0);
        Tr(sAtk2, sIdle, "AttackCombo", AnimatorConditionMode.Equals, 0);
        Tr(sAtk3, sIdle, "AttackCombo", AnimatorConditionMode.Equals, 0);

        // Hurt / Dead / Dash（AnyState）
        TrAny(sm, sHurt, "Hurt", AnimatorConditionMode.If, 0);
        TrAny(sm, sDead, "Dead", AnimatorConditionMode.If, 0);
        TrAny(sm, sDash, "Dash", AnimatorConditionMode.If, 0);

        // 終端 → Idle
        TrExit(sHurt, sIdle);
        TrExit(sDash, sIdle);

        EditorUtility.SetDirty(ctrl);
        AssetDatabase.SaveAssets();
        Debug.Log($"[Archer] Base Controller 作成: {ctrlPath}");
        return ctrl;
    }

    // =========================================================
    //  Override Controller 作成（RED / GREEN）
    // =========================================================
    static void MakeOverrideController(
        AnimatorController baseCtrl,
        Dictionary<string, AnimationClip> baseClips,
        Dictionary<string, AnimationClip> newClips,
        string prefix, string outPath)
    {
        string path = $"{outPath}/{prefix}_Controller.overrideController";
        AssetDatabase.DeleteAsset(path);

        var ov = new AnimatorOverrideController(baseCtrl);
        AssetDatabase.CreateAsset(ov, path);

        var overrides = new List<KeyValuePair<AnimationClip, AnimationClip>>();
        ov.GetOverrides(overrides);

        for (int i = 0; i < overrides.Count; i++)
        {
            var baseClip = overrides[i].Key;
            if (baseClip == null) continue;

            // ベースクリップ名（例 AB_Idle）のサフィックス（Idle）で対応するnewClipを探す
            string suffix = baseClip.name.Contains("_") ? baseClip.name[(baseClip.name.IndexOf('_') + 1)..] : baseClip.name;
            string newKey = $"{prefix}_{suffix}";
            if (newClips.TryGetValue(newKey, out var newClip))
                overrides[i] = new KeyValuePair<AnimationClip, AnimationClip>(baseClip, newClip);
        }

        ov.ApplyOverrides(overrides);
        EditorUtility.SetDirty(ov);
        AssetDatabase.SaveAssets();
        Debug.Log($"[Archer] Override Controller 作成: {path}");
    }

    // =========================================================
    //  Prefab 作成
    // =========================================================
    static void MakePrefab(RuntimeAnimatorController ctrl, Dictionary<string, AnimationClip> clips,
        string prefix, string outPath, string prefabName)
    {
        var go = new GameObject(prefabName);

        var sr = go.AddComponent<SpriteRenderer>();
        string idleKey = $"{prefix}_Idle";
        if (clips.TryGetValue(idleKey, out var idleClip) && idleClip != null)
        {
            var bind = EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite");
            var keys = AnimationUtility.GetObjectReferenceCurve(idleClip, bind);
            if (keys != null && keys.Length > 0) sr.sprite = keys[0].value as Sprite;
        }
        sr.sortingLayerName = "Default";
        sr.sortingOrder     = 0;

        var anim = go.AddComponent<Animator>();
        anim.runtimeAnimatorController = ctrl;

        var rb = go.AddComponent<Rigidbody2D>();
        rb.gravityScale = 1f;
        rb.constraints  = RigidbodyConstraints2D.FreezeRotation;
        rb.mass         = 100f;

        var col = go.AddComponent<CapsuleCollider2D>();
        col.size   = new Vector2(0.6f, 1.4f);
        col.offset = new Vector2(0f, 0.7f);

        go.AddComponent<EnemyAI>();

        string prefabPath = $"{outPath}/{prefabName}.prefab";
        PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
        Object.DestroyImmediate(go);
        Debug.Log($"[Archer] Prefab 作成: {prefabPath}");
    }

    // =========================================================
    //  ヘルパー
    // =========================================================
    static AnimatorState St(AnimatorStateMachine sm, string name, AnimationClip clip, Vector3 pos, bool isDefault = false)
    {
        var s = sm.AddState(name, pos);
        if (clip != null) s.motion = clip;
        s.writeDefaultValues = true;
        if (isDefault) sm.defaultState = s;
        return s;
    }

    static void Tr(AnimatorState from, AnimatorState to, string param, AnimatorConditionMode mode, float threshold)
    {
        var t = from.AddTransition(to);
        t.AddCondition(mode, threshold, param);
        t.duration = 0f; t.hasExitTime = false;
    }

    static void TrAny(AnimatorStateMachine sm, AnimatorState to, string param, AnimatorConditionMode mode, float threshold)
    {
        var t = sm.AddAnyStateTransition(to);
        t.AddCondition(mode, threshold, param);
        t.duration = 0f; t.hasExitTime = false; t.canTransitionToSelf = false;
    }

    static void TrExit(AnimatorState from, AnimatorState to)
    {
        var t = from.AddTransition(to);
        t.hasExitTime = true; t.exitTime = 0.95f; t.duration = 0f;
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        string folder = System.IO.Path.GetFileName(path);
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, folder);
    }
}
