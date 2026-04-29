using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.U2D.Sprites;
using UnityEngine;

/// <summary>
/// FULL_Samurai 2D Pixel Art v1.2 に残りのすべてのアクションを追加するエディタツール。
/// Tools > FullSamurai > 全アクション追加（DASH・JUMP・THROW・HEAL） から実行。
///
/// 事前に「FULL_Samurai セットアップ」を実行して
/// FullSamuraiController.controller を生成しておいてください。
///
/// 追加されるアクション:
///   DASH         → EnemyAI.canDash をオン
///   JUMP ATTACK  → EnemyAI.canJumpAttack をオン
///   AIR ATTACK   → EnemyAI.canAirAttack をオン
///   THROW        → EnemyAI.canThrow をオン、shurikenPrefab に FSShurikenPrefab をセット
///   HEALING      → EnemyAI.canHeal をオン、startHp を 2 以上に設定
/// </summary>
public class FullSamuraiSpecialSetup
{
    const string SPRITE_BASE = "Assets/Samurai/FULL_Samurai 2D Pixel Art v1.2/FULL_Samurai 2D Pixel Art v1.2/Sprites";
    const string SPRITE_ROOT = "Assets/Samurai/FULL_Samurai 2D Pixel Art v1.2/FULL_Samurai 2D Pixel Art v1.2";
    const string OUT_PATH    = "Assets/Animations/FullSamurai";
    const string CTRL_PATH   = "Assets/Animations/FullSamurai/FullSamuraiController.controller";
    const float  FPS         = 12f;
    const float  PPU         = 96f;  // FullSamurai は 96×96 固定グリッド

    [MenuItem("Tools/FullSamurai/全アクション追加（DASH・JUMP・THROW・HEAL）")]
    public static void SetupAll()
    {
        // Animator ウィンドウが開いていると DeleteAsset で NullReferenceException が出るため先に閉じる
        foreach (var w in Resources.FindObjectsOfTypeAll<EditorWindow>())
            if (w.GetType().Name == "AnimatorControllerTool") w.Close();

        // 1. スプライトスライス（追加分）
        // DASH は FullSamuraiSetup で既にスライス済み → 念のため再実行
        foreach (var name in new[] {
            "DASH", "JUMP-START", "JUMP-FALL", "AIR ATTACK",
            "THROW", "HEALING", "HEALING NO EFFECT",
            "WALL CONTACT", "WALL SLIDE", "WALL JUMP" })
            SliceFixed96($"{SPRITE_BASE}/{name}.png");
        // 手裏剣はルートフォルダに別途ある（タイトスライス）
        SliceTight($"{SPRITE_ROOT}/shuriken.png");
        AssetDatabase.Refresh();

        // 2. アニメクリップ作成
        var dashClip      = BuildClip("DASH",             "FS_Dash",        SPRITE_BASE, loop: false);
        var jumpStartClip = BuildClip("JUMP-START",       "FS_JumpStart",   SPRITE_BASE, loop: false);
        var jumpFallClip  = BuildClip("JUMP-FALL",        "FS_JumpFall",    SPRITE_BASE, loop: false);
        var airAtkClip    = BuildClip("AIR ATTACK",       "FS_AirAttack",   SPRITE_BASE, loop: false);
        var throwClip     = BuildClip("THROW",            "FS_Throw",       SPRITE_BASE, loop: false);
        var healClip      = BuildClip("HEALING",          "FS_Healing",     SPRITE_BASE, loop: false);
        var healFailClip  = BuildClip("HEALING NO EFFECT","FS_HealFail",    SPRITE_BASE, loop: false);
        var wallContactClip = BuildClip("WALL CONTACT",   "FS_WallContact", SPRITE_BASE, loop: false);
        var wallSlideClip   = BuildClip("WALL SLIDE",     "FS_WallSlide",   SPRITE_BASE, loop: true);
        var wallJumpClip    = BuildClip("WALL JUMP",      "FS_WallJump",    SPRITE_BASE, loop: false);
        var shurikenClip  = BuildClip("shuriken",         "FS_Shuriken",    SPRITE_ROOT, loop: true);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 3. 手裏剣プレハブ作成
        MakeShurikenPrefab(shurikenClip);

        // 4. FullSamuraiController にステート追加
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(CTRL_PATH);
        if (ctrl == null)
        {
            Debug.LogError($"[FullSamuraiSpecial] Controller が見つかりません: {CTRL_PATH}\n" +
                           "先に「Tools > Samurai > FULL_Samurai セットアップ」を実行してください。");
            return;
        }
        AddToController(ctrl, dashClip, jumpStartClip, jumpFallClip,
                        airAtkClip, throwClip, healClip, healFailClip,
                        wallContactClip, wallSlideClip, wallJumpClip);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("✅ FullSamurai 全アクション追加完了");
        EditorUtility.DisplayDialog("完了",
            "FullSamurai に全アクションを追加しました。\n\n" +
            "━━ 各アクションの有効化 ━━\n" +
            "EnemyAI Inspector の [オプションアクション] で:\n" +
            "  Can Dash          → DASH\n" +
            "  Can Jump Attack   → JUMP ATTACK\n" +
            "  Can Air Attack    → AIR ATTACK\n" +
            "  Can Throw         → THROW（手裏剣）\n" +
            "  Can Heal          → HEALING / HEALING NO EFFECT\n" +
            "  Can Wall Behavior → WALL CONTACT/SLIDE/JUMP\n\n" +
            "THROW: Shuriken Prefab に FSShurikenPrefab をセット\n" +
            "       Throw Clip に FS_Throw.anim をセット\n" +
            "HEAL:  [HP] の Start Hp を 2 以上に設定してください",
            "OK");
    }

    // -------------------------------------------------------
    //  スプライトスライス（96×96 固定グリッド）
    // -------------------------------------------------------
    static void SliceFixed96(string assetPath)
    {
        var imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (imp == null) { Debug.LogWarning($"[FullSamuraiSpecial] 見つかりません: {assetPath}"); return; }

        imp.spriteImportMode    = SpriteImportMode.Multiple;
        imp.spritePixelsPerUnit = PPU;
        imp.filterMode          = FilterMode.Point;
        imp.textureCompression  = TextureImporterCompression.Uncompressed;
        imp.mipmapEnabled       = false;
        imp.alphaIsTransparency = true;
        imp.isReadable          = true;   // 幅計算で GetPixels 系を使う場合の安全策
        imp.SaveAndReimport();

        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        if (tex == null) return;

        int    cols = Mathf.Max(1, tex.width / 96);
        string bn   = System.IO.Path.GetFileNameWithoutExtension(assetPath);

        var rects = new SpriteRect[cols];
        for (int c = 0; c < cols; c++)
            rects[c] = new SpriteRect
            {
                name      = $"{bn}_{c}",
                rect      = new Rect(c * 96, 0, 96, tex.height),
                pivot     = new Vector2(0.5f, 0f),
                alignment = SpriteAlignment.BottomCenter,
            };

        var factory = new SpriteDataProviderFactories();
        factory.Init();
        var dp = factory.GetSpriteEditorDataProviderFromObject(imp);
        dp.InitSpriteEditorDataProvider();
        dp.SetSpriteRects(rects);
        dp.Apply();
        (dp.targetObject as AssetImporter)?.SaveAndReimport();
        Debug.Log($"[FullSamuraiSpecial] スライス(96px): {bn} ({cols}フレーム)");
    }

    // -------------------------------------------------------
    //  スプライトスライス（タイトスライス：手裏剣用）
    // -------------------------------------------------------
    static void SliceTight(string assetPath)
    {
        var imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (imp == null) { Debug.LogWarning($"[FullSamuraiSpecial] 見つかりません: {assetPath}"); return; }

        imp.spriteImportMode    = SpriteImportMode.Multiple;
        imp.spritePixelsPerUnit = PPU;
        imp.filterMode          = FilterMode.Point;
        imp.textureCompression  = TextureImporterCompression.Uncompressed;
        imp.mipmapEnabled       = false;
        imp.alphaIsTransparency = true;
        imp.isReadable          = true;   // GetPixels32() に必要
        imp.SaveAndReimport();

        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        if (tex == null) return;

        string bn    = System.IO.Path.GetFileNameWithoutExtension(assetPath);
        var    rects = TightSlice(tex, bn);
        if (rects.Length == 0) { Debug.LogWarning($"[FullSamuraiSpecial] フレーム未検出: {assetPath}"); return; }

        var factory = new SpriteDataProviderFactories();
        factory.Init();
        var dp = factory.GetSpriteEditorDataProviderFromObject(imp);
        dp.InitSpriteEditorDataProvider();
        dp.SetSpriteRects(rects);
        dp.Apply();
        (dp.targetObject as AssetImporter)?.SaveAndReimport();
        Debug.Log($"[FullSamuraiSpecial] スライス(タイト): {bn} ({rects.Length}フレーム)");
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

        var  frames  = new List<(int x0, int x1)>();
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
                pivot     = new Vector2(0.5f, 0.5f),
                alignment = SpriteAlignment.Center,
            };
        return result;
    }

    // -------------------------------------------------------
    //  アニメクリップ生成
    // -------------------------------------------------------
    static AnimationClip BuildClip(string pngName, string clipName, string folder, bool loop)
    {
        string path = $"{folder}/{pngName}.png";
        var sprites = AssetDatabase.LoadAllAssetsAtPath(path)
            .OfType<Sprite>()
            .OrderBy(s => { int i = s.name.LastIndexOf('_'); return i >= 0 && int.TryParse(s.name[(i+1)..], out int n) ? n : 0; })
            .ToArray();

        if (sprites.Length == 0) { Debug.LogError($"[FullSamuraiSpecial] スプライトなし: {path}"); return null; }

        var clip     = new AnimationClip { frameRate = FPS, name = clipName };
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = loop;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        clip.wrapMode = loop ? WrapMode.Loop : WrapMode.ClampForever;

        var keys = new ObjectReferenceKeyframe[sprites.Length];
        for (int i = 0; i < sprites.Length; i++)
            keys[i] = new ObjectReferenceKeyframe { time = i / FPS, value = sprites[i] };
        AnimationUtility.SetObjectReferenceCurve(clip,
            EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite"), keys);

        string savePath = $"{OUT_PATH}/{clipName}.anim";
        AssetDatabase.DeleteAsset(savePath);
        AssetDatabase.CreateAsset(clip, savePath);
        Debug.Log($"[FullSamuraiSpecial] クリップ: {savePath} ({sprites.Length}フレーム)");
        return AssetDatabase.LoadAssetAtPath<AnimationClip>(savePath);
    }

    // -------------------------------------------------------
    //  手裏剣プレハブ（ShurikenProjectile を再利用）
    // -------------------------------------------------------
    static GameObject MakeShurikenPrefab(AnimationClip spinClip)
    {
        // Animator Controller
        string ctrlPath = $"{OUT_PATH}/FSShurikenCtrl.controller";
        AssetDatabase.DeleteAsset(ctrlPath);
        foreach (var w in Resources.FindObjectsOfTypeAll<EditorWindow>())
            if (w.GetType().Name == "AnimatorControllerTool") w.Close();

        var ctrl  = AnimatorController.CreateAnimatorControllerAtPath(ctrlPath);
        var sm    = ctrl.layers[0].stateMachine;
        var state = sm.AddState("Spin", new Vector3(200, 100));
        if (spinClip != null) state.motion = spinClip;
        state.writeDefaultValues = true;
        sm.defaultState          = state;
        EditorUtility.SetDirty(ctrl);
        AssetDatabase.SaveAssets();

        // GameObject
        var go = new GameObject("FSShurikenPrefab");
        var sr  = go.AddComponent<SpriteRenderer>();
        if (spinClip != null)
        {
            var keys = AnimationUtility.GetObjectReferenceCurve(spinClip,
                EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite"));
            if (keys != null && keys.Length > 0) sr.sprite = keys[0].value as Sprite;
        }
        sr.sortingLayerName = "Default";
        sr.sortingOrder     = 5;

        if (spinClip != null)
        {
            var anim = go.AddComponent<Animator>();
            anim.runtimeAnimatorController = ctrl;
        }
        go.AddComponent<ShurikenProjectile>();

        string prefabPath = $"{OUT_PATH}/FSShurikenPrefab.prefab";
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
        Object.DestroyImmediate(go);
        Debug.Log($"[FullSamuraiSpecial] Shuriken プレハブ: {prefabPath}");
        return prefab;
    }

    // -------------------------------------------------------
    //  FullSamuraiController に新ステートを追加
    // -------------------------------------------------------
    static void AddToController(AnimatorController ctrl,
        AnimationClip dashClip,
        AnimationClip jumpStartClip, AnimationClip jumpFallClip,
        AnimationClip airAtkClip, AnimationClip throwClip,
        AnimationClip healClip, AnimationClip healFailClip,
        AnimationClip wallContactClip, AnimationClip wallSlideClip, AnimationClip wallJumpClip)
    {
        foreach (var w in Resources.FindObjectsOfTypeAll<EditorWindow>())
            if (w.GetType().Name == "AnimatorControllerTool") w.Close();

        var sm = ctrl.layers[0].stateMachine;

        // パラメータ追加（重複チェック）
        void AddParam(string name, AnimatorControllerParameterType type)
        {
            if (!ctrl.parameters.Any(p => p.name == name))
                ctrl.AddParameter(name, type);
        }
        AddParam("Dash",        AnimatorControllerParameterType.Trigger);
        AddParam("JumpAttack",  AnimatorControllerParameterType.Trigger);
        AddParam("AirAttack",   AnimatorControllerParameterType.Trigger);
        AddParam("Throw",       AnimatorControllerParameterType.Trigger);
        AddParam("Heal",        AnimatorControllerParameterType.Trigger);
        AddParam("HealFail",    AnimatorControllerParameterType.Trigger);
        AddParam("WallContact", AnimatorControllerParameterType.Trigger);
        AddParam("WallSlide",   AnimatorControllerParameterType.Trigger);
        AddParam("WallJump",    AnimatorControllerParameterType.Trigger);

        // Idle ステートを検索
        AnimatorState idleState = null;
        foreach (var cs in sm.states)
            if (cs.state.name == "Idle") { idleState = cs.state; break; }

        // ステート追加ヘルパー（戻り値: 追加 or 既存ステート）
        AnimatorState AddState(string name, AnimationClip clip, string trigger, Vector3 pos,
            bool addIdleReturn = true)
        {
            var existing = sm.states.FirstOrDefault(s => s.state.name == name);
            if (existing.state != null)
            {
                Debug.Log($"[FullSamuraiSpecial] {name} は既存のためスキップ");
                return existing.state;
            }
            if (clip == null) { Debug.LogWarning($"[FullSamuraiSpecial] クリップ null: {name}"); return null; }

            var s = sm.AddState(name, pos);
            s.motion             = clip;
            s.writeDefaultValues = true;

            if (trigger != null)
            {
                var t1 = sm.AddAnyStateTransition(s);
                t1.AddCondition(AnimatorConditionMode.If, 0, trigger);
                t1.duration = 0f; t1.hasExitTime = false; t1.canTransitionToSelf = false;
            }

            if (addIdleReturn && idleState != null)
            {
                var t2 = s.AddTransition(idleState);
                t2.hasExitTime = true; t2.exitTime = 0.95f; t2.duration = 0f;
            }
            Debug.Log($"[FullSamuraiSpecial] ステート追加: {name}");
            return s;
        }

        // ── DASH ──
        AddState("Dash", dashClip, "Dash", new Vector3(280, 490));

        // ── JUMP ATTACK: JumpStart → JumpFall → Idle ──
        var jumpStartState = AddState("JumpStart", jumpStartClip, "JumpAttack",
                                       new Vector3(480, 490), addIdleReturn: false);
        var jumpFallState  = AddState("JumpFall",  jumpFallClip,  null,
                                       new Vector3(680, 490), addIdleReturn: true);
        // JumpStart → JumpFall（exitTime で自動遷移）
        if (jumpStartState != null && jumpFallState != null &&
            !jumpStartState.transitions.Any(t => t.destinationState == jumpFallState))
        {
            var tf = jumpStartState.AddTransition(jumpFallState);
            tf.hasExitTime = true; tf.exitTime = 0.90f; tf.duration = 0f;
        }

        // ── AIR ATTACK ──
        AddState("AirAttack", airAtkClip,  "AirAttack", new Vector3(880, 490));

        // ── THROW ──
        AddState("Throw",     throwClip,   "Throw",     new Vector3(1080, 490));

        // ── HEALING ──
        AddState("Heal",      healClip,    "Heal",      new Vector3(280, 620));

        // ── HEALING NO EFFECT ──
        AddState("HealFail",  healFailClip,"HealFail",  new Vector3(480, 620));

        // ── WALL BEHAVIOR: WallContact → WallSlide → WallJump → Idle ──
        // WallSlide はループ（コルーチン側で時間を制御）
        var wallContactState = AddState("WallContact", wallContactClip, "WallContact",
                                         new Vector3(680, 620), addIdleReturn: false);
        var wallSlideState   = AddState("WallSlide",   wallSlideClip,   "WallSlide",
                                         new Vector3(880, 620), addIdleReturn: false);
        var wallJumpState    = AddState("WallJump",    wallJumpClip,    "WallJump",
                                         new Vector3(1080, 620), addIdleReturn: true);

        // WallContact → WallSlide（exitTime 自動遷移）
        if (wallContactState != null && wallSlideState != null &&
            !wallContactState.transitions.Any(t => t.destinationState == wallSlideState))
        {
            var tc = wallContactState.AddTransition(wallSlideState);
            tc.hasExitTime = true; tc.exitTime = 0.90f; tc.duration = 0f;
        }
        // WallSlide → WallJump は WallJump Trigger で行う（コルーチン制御）

        EditorUtility.SetDirty(ctrl);
    }
}
