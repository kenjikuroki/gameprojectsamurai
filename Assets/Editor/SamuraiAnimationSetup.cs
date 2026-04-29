using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

public class SamuraiAnimationSetup
{
    private const string SpritePath   = "Assets/Samurai/Samurai #4 2D Pixel Art v1.1/Samurai #4 2D Pixel Art v1.1/Samurai #4 2D Pixel Art v1.1/Sprites";
    private const string PandaSpritePath = "Assets/Samurai/Samurai Panda 2D Pixel Art/Samurai Panda 2D Pixel Art/Samurai Panda 2D Pixel Art/Sprites";
    private const string OutputPath   = "Assets/Animations";
    private const string EnemyOutPath = "Assets/Animations/Enemy";
    private const float  FPS          = 12f;

    // -------------------------------------------------------
    //  敵（パンダ）アニメーション & コントローラー全生成
    // -------------------------------------------------------
    [MenuItem("Tools/Samurai/敵（パンダ）アニメーション & コントローラー生成")]
    public static void CreateEnemyAll()
    {
        // 出力フォルダ作成
        if (!AssetDatabase.IsValidFolder(EnemyOutPath))
            AssetDatabase.CreateFolder("Assets/Animations", "Enemy");

        AssetDatabase.StartAssetEditing();
        try
        {
            var idle  = CreateClipFrom(PandaSpritePath, "IDLE",     EnemyOutPath, "E_Idle",    loop: true);
            var run   = CreateClipFrom(PandaSpritePath, "RUN",      EnemyOutPath, "E_Run",     loop: true);
            var atk1  = CreateClipFrom(PandaSpritePath, "ATTACK 1", EnemyOutPath, "E_Attack1", loop: false);
            var atk2  = CreateClipFrom(PandaSpritePath, "ATTACK 2", EnemyOutPath, "E_Attack2", loop: false);
            var atk3  = CreateClipFrom(PandaSpritePath, "ATTACK 3", EnemyOutPath, "E_Attack3", loop: false);
            var guard = CreateClipFrom(PandaSpritePath, "DEFEND",   EnemyOutPath, "E_Guard",   loop: true);
            var hurt  = CreateClipFrom(PandaSpritePath, "HURT",     EnemyOutPath, "E_Hurt",    loop: false);
            CreateEnemyController(idle, run, atk1, atk2, atk3, guard, hurt);
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }
        Debug.Log("✅ PandaController と全アニメーションを生成しました！");
    }

    static void CreateEnemyController(AnimationClip idle, AnimationClip run,
        AnimationClip atk1, AnimationClip atk2, AnimationClip atk3,
        AnimationClip guard, AnimationClip hurt)
    {
        string path = $"{EnemyOutPath}/PandaController.controller";
        AssetDatabase.DeleteAsset(path);
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);

        ctrl.AddParameter("Speed",       AnimatorControllerParameterType.Float);
        ctrl.AddParameter("AttackCombo", AnimatorControllerParameterType.Int);
        ctrl.AddParameter("Guard",       AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("Hurt",        AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("RunSpeedMult",AnimatorControllerParameterType.Float);

        foreach (var p in ctrl.parameters)
            if (p.name == "RunSpeedMult") { p.defaultFloat = 1f; break; }

        var root = ctrl.layers[0].stateMachine;

        var stIdle  = AddState(root, "Idle",    idle,  new Vector3(200,  50));
        var stRun   = AddState(root, "Run",     run,   new Vector3(200, 160));
        var stAtk1  = AddState(root, "Attack1", atk1,  new Vector3(480,  50));
        var stAtk2  = AddState(root, "Attack2", atk2,  new Vector3(680,  50));
        var stAtk3  = AddState(root, "Attack3", atk3,  new Vector3(880,  50));
        var stGuard = AddState(root, "Guard",   guard, new Vector3(200, 270));
        var stHurt  = AddState(root, "Hurt",    hurt,  new Vector3(480, 270));

        stRun.speedParameterActive = true;
        stRun.speedParameter = "RunSpeedMult";

        root.defaultState = stIdle;

        // Idle ↔ Run
        AddTrans(stIdle, stRun,  "Speed", AnimatorConditionMode.Greater, 0.01f);
        AddTrans(stRun,  stIdle, "Speed", AnimatorConditionMode.Less,    0.01f);

        // AnyState → Guard
        var ag = root.AddAnyStateTransition(stGuard);
        ag.AddCondition(AnimatorConditionMode.If, 0, "Guard");
        ag.duration = 0f; ag.hasExitTime = false; ag.canTransitionToSelf = false;

        // Guard → Idle
        AddTrans(stGuard, stIdle, "Guard", AnimatorConditionMode.IfNot, 0);

        // AnyState → Attack1
        var aa = root.AddAnyStateTransition(stAtk1);
        aa.AddCondition(AnimatorConditionMode.Equals, 1, "AttackCombo");
        aa.duration = 0f; aa.hasExitTime = false; aa.canTransitionToSelf = false;

        // Attack1 → Attack2 / Idle
        AddTrans(stAtk1, stAtk2, "AttackCombo", AnimatorConditionMode.Equals, 2);
        AddTrans(stAtk1, stIdle, "AttackCombo", AnimatorConditionMode.Equals, 0);
        // Attack2 → Attack3 / Idle
        AddTrans(stAtk2, stAtk3, "AttackCombo", AnimatorConditionMode.Equals, 3);
        AddTrans(stAtk2, stIdle, "AttackCombo", AnimatorConditionMode.Equals, 0);
        // Attack3 → Idle
        AddTrans(stAtk3, stIdle, "AttackCombo", AnimatorConditionMode.Equals, 0);

        // AnyState → Hurt（スタガー）
        var ah = root.AddAnyStateTransition(stHurt);
        ah.AddCondition(AnimatorConditionMode.If, 0, "Hurt");
        ah.duration = 0f; ah.hasExitTime = false; ah.canTransitionToSelf = false;

        // Hurt → Idle（exitTime で自動復帰）
        var hToI = stHurt.AddTransition(stIdle);
        hToI.hasExitTime = true; hToI.exitTime = 0.9f; hToI.duration = 0f;

        EditorUtility.SetDirty(ctrl);
    }

    // -------------------------------------------------------
    //  汎用クリップ生成（スプライトパス指定版）
    // -------------------------------------------------------
    static AnimationClip CreateClipFrom(string spritePath, string spritePrefix,
        string outPath, string clipName, bool loop)
    {
        string texturePath = $"{spritePath}/{spritePrefix}.png";
        var sprites = AssetDatabase.LoadAllAssetsAtPath(texturePath)
            .OfType<Sprite>()
            .OrderBy(s => s.name)
            .ToArray();

        if (sprites.Length == 0)
        {
            Debug.LogError($"スプライトが見つかりません: {texturePath}");
            return null;
        }

        var clip = new AnimationClip { frameRate = FPS, name = clipName };
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = loop;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        clip.wrapMode = loop ? WrapMode.Loop : WrapMode.ClampForever;

        var keys = new ObjectReferenceKeyframe[sprites.Length];
        for (int i = 0; i < sprites.Length; i++)
            keys[i] = new ObjectReferenceKeyframe { time = i / FPS, value = sprites[i] };

        var binding = EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite");
        AnimationUtility.SetObjectReferenceCurve(clip, binding, keys);

        string savePath = $"{outPath}/{clipName}.anim";
        AssetDatabase.DeleteAsset(savePath);           // 古いものを削除してから再作成
        AssetDatabase.CreateAsset(clip, savePath);

        return AssetDatabase.LoadAssetAtPath<AnimationClip>(savePath);
    }

    // -------------------------------------------------------
    //  アニメーション & コントローラー全生成
    // -------------------------------------------------------
    [MenuItem("Tools/Samurai/アニメーション & コントローラー生成")]
    public static void CreateAll()
    {
        AssetDatabase.StartAssetEditing();
        try
        {
            var idle  = CreateClip("IDLE",     "Idle",    loop: true,  fps: FPS);
            var run   = CreateClip("RUN",      "Run",     loop: true,  fps: FPS);
            var atk1  = CreateClip("ATTACK 1", "Attack1", loop: false, fps: FPS);
            var atk2  = CreateClip("ATTACK 2", "Attack2", loop: false, fps: FPS);
            var atk3  = CreateClip("ATTACK 3", "Attack3", loop: false, fps: FPS);
            var guard = CreateClip("DEFEND",   "Guard",   loop: true,  fps: FPS);
            CreateController(idle, run, atk1, atk2, atk3, guard);
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }
        Debug.Log("✅ SamuraiController と全アニメーションを生成しました！");
    }

    // -------------------------------------------------------
    //  後退アニメーション対応パッチ（Run ステートに RunSpeedMult を適用）
    // -------------------------------------------------------
    // 廃止：後退クリップ生成（逆再生2・6コマ除外）に統合済み
    // [MenuItem("Tools/Samurai/後退アニメーション対応（Runを逆再生可能にする）")]
    public static void PatchBackstep()
    {
        string path = $"{OutputPath}/SamuraiController.controller";
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
        if (ctrl == null)
        {
            Debug.LogError("SamuraiController が見つかりません。先にアニメーション生成を実行してください。");
            return;
        }

        // RunSpeedMult パラメーターを追加（なければ）
        if (!ctrl.parameters.Any(p => p.name == "RunSpeedMult"))
        {
            ctrl.AddParameter("RunSpeedMult", AnimatorControllerParameterType.Float);
            // デフォルト値 1
            foreach (var p in ctrl.parameters)
                if (p.name == "RunSpeedMult") { p.defaultFloat = 1f; break; }
        }

        // Run ステートにスピードパラメーターを設定
        var sm = ctrl.layers[0].stateMachine;
        bool patched = false;
        foreach (var cs in sm.states)
        {
            if (cs.state.name == "Run")
            {
                cs.state.speedParameterActive = true;
                cs.state.speedParameter = "RunSpeedMult";
                EditorUtility.SetDirty(cs.state);
                patched = true;
                break;
            }
        }

        if (patched)
        {
            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
            Debug.Log("✅ 後退アニメーション対応完了！ Run ステートが RunSpeedMult で逆再生できるようになりました。");
        }
        else
        {
            Debug.LogError("Run ステートが見つかりませんでした。");
        }
    }

    // -------------------------------------------------------
    //  後退専用クリップ生成（Run逆再生の2・6コマ目をスキップ）
    // -------------------------------------------------------
    [MenuItem("Tools/Samurai/後退クリップ生成（逆再生2・6コマ除外）")]
    public static void PatchBackstepClip()
    {
        string ctrlPath = $"{OutputPath}/SamuraiController.controller";
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ctrlPath);
        if (ctrl == null) { Debug.LogError("SamuraiController が見つかりません。"); return; }

        // RUN スプライトを逆順にしてコマ2・6（index 1・5）を除外
        string texturePath = $"{SpritePath}/RUN.png";
        var sprites = AssetDatabase.LoadAllAssetsAtPath(texturePath)
            .OfType<Sprite>()
            .OrderBy(s => s.name)
            .ToArray();
        if (sprites.Length == 0) { Debug.LogError($"スプライトが見つかりません: {texturePath}"); return; }

        var reversed = sprites.Reverse().ToList();
        // 逆再生の6コマ目（index 5）を先に消してから2コマ目（index 1）を消す
        if (reversed.Count > 5) reversed.RemoveAt(5);
        if (reversed.Count > 1) reversed.RemoveAt(1);

        var clip = new AnimationClip { frameRate = FPS, name = "Backstep" };
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = true;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        clip.wrapMode = WrapMode.Loop;

        var keys = new ObjectReferenceKeyframe[reversed.Count];
        for (int i = 0; i < reversed.Count; i++)
            keys[i] = new ObjectReferenceKeyframe { time = i / FPS, value = reversed[i] };
        var binding = EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite");
        AnimationUtility.SetObjectReferenceCurve(clip, binding, keys);

        string clipPath = $"{OutputPath}/Backstep.anim";
        AssetDatabase.DeleteAsset(clipPath);
        AssetDatabase.CreateAsset(clip, clipPath);
        clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);

        // Backstep ステートを追加（なければ）
        var sm = ctrl.layers[0].stateMachine;
        AnimatorState stRun      = null;
        AnimatorState stBackstep = null;
        AnimatorState stIdle     = null;
        foreach (var cs in sm.states)
        {
            if (cs.state.name == "Run")      stRun      = cs.state;
            if (cs.state.name == "Backstep") stBackstep = cs.state;
            if (cs.state.name == "Idle")     stIdle     = cs.state;
        }

        if (stBackstep == null)
            stBackstep = sm.AddState("Backstep", new Vector3(250, 130));

        stBackstep.motion             = clip;
        stBackstep.writeDefaultValues  = true;
        stBackstep.speedParameterActive = false;
        stBackstep.speed               = 0.5f;

        // RunSpeedMult パラメーターを確保
        if (!ctrl.parameters.Any(p => p.name == "RunSpeedMult"))
            ctrl.AddParameter("RunSpeedMult", AnimatorControllerParameterType.Float);

        // Run ステートの speedParameter を完全に無効化（逆再生しない）
        if (stRun != null)
        {
            stRun.speedParameterActive = false;
            stRun.speed = 1f;
            EditorUtility.SetDirty(stRun);
        }

        // 既存の Backstep トランジションを削除して再作成
        foreach (var t in sm.anyStateTransitions.ToArray())
            if (t.destinationState != null && t.destinationState.name == "Backstep")
                sm.RemoveAnyStateTransition(t);

        // AnyState → Backstep（Speed > 0.1 かつ RunSpeedMult < 0）
        var toBackstep = sm.AddAnyStateTransition(stBackstep);
        toBackstep.AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");
        toBackstep.AddCondition(AnimatorConditionMode.Less,    0f,   "RunSpeedMult");
        toBackstep.duration = 0f; toBackstep.hasExitTime = false; toBackstep.canTransitionToSelf = false;

        // Backstep → Idle
        if (stIdle != null)
        {
            foreach (var t in stBackstep.transitions.ToArray())
                stBackstep.RemoveTransition(t);
            var toIdle = stBackstep.AddTransition(stIdle);
            toIdle.AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");
            toIdle.duration = 0f; toIdle.hasExitTime = false;
        }

        EditorUtility.SetDirty(ctrl);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("✅ Backstep クリップ生成・ステート追加完了！");
    }

    // -------------------------------------------------------
    //  パリィアニメーション追加（Attack2 前半を使用）
    // -------------------------------------------------------
    [MenuItem("Tools/Samurai/パリィアニメーション追加")]
    public static void PatchParry()
    {
        string ctrlPath = $"{OutputPath}/SamuraiController.controller";
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ctrlPath);
        if (ctrl == null) { Debug.LogError("SamuraiController が見つかりません。"); return; }

        if (!ctrl.parameters.Any(p => p.name == "Parry"))
            ctrl.AddParameter("Parry", AnimatorControllerParameterType.Trigger);

        var sm = ctrl.layers[0].stateMachine;

        // 既存の Parry ステートを削除してから再作成
        foreach (var cs in sm.states.ToArray())
            if (cs.state.name == "Parry") { sm.RemoveState(cs.state); break; }
        // Parry への AnyState トランジションも削除
        foreach (var t in sm.anyStateTransitions.ToArray())
            if (t.destinationState != null && t.destinationState.name == "Parry")
                sm.RemoveAnyStateTransition(t);

        // Attack2 のスプライトを逆順＋逆再生の4コマ目（index 3）をスキップして Parry クリップ生成
        string texturePath = $"{SpritePath}/ATTACK 2.png";
        var sprites = AssetDatabase.LoadAllAssetsAtPath(texturePath)
            .OfType<Sprite>()
            .OrderBy(s => s.name)
            .ToArray();
        if (sprites.Length == 0) { Debug.LogError($"スプライトが見つかりません: {texturePath}"); return; }

        var reversed = sprites.Reverse().ToList();
        if (reversed.Count > 3) reversed.RemoveAt(3); // 逆再生の4コマ目を除外

        var parryClip = new AnimationClip { frameRate = FPS, name = "Parry" };
        var pSettings = AnimationUtility.GetAnimationClipSettings(parryClip);
        pSettings.loopTime = false;
        AnimationUtility.SetAnimationClipSettings(parryClip, pSettings);
        parryClip.wrapMode = WrapMode.ClampForever;

        var pKeys = new ObjectReferenceKeyframe[reversed.Count];
        for (int i = 0; i < reversed.Count; i++)
            pKeys[i] = new ObjectReferenceKeyframe { time = i / FPS, value = reversed[i] };
        var pBinding = EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite");
        AnimationUtility.SetObjectReferenceCurve(parryClip, pBinding, pKeys);

        string parryPath = $"{OutputPath}/Parry.anim";
        AssetDatabase.DeleteAsset(parryPath);
        AssetDatabase.CreateAsset(parryClip, parryPath);
        parryClip = AssetDatabase.LoadAssetAtPath<AnimationClip>(parryPath);

        AnimatorState stIdle = null;
        foreach (var cs in sm.states)
            if (cs.state.name == "Idle") { stIdle = cs.state; break; }

        // Parry ステート（逆再生 Attack2 クリップ）
        var stParry = sm.AddState("Parry", new Vector3(680, 270));
        stParry.motion = parryClip;
        stParry.writeDefaultValues = true;

        // Parry → Idle（最後まで再生したら遷移）
        if (stIdle != null)
        {
            var toIdle = stParry.AddTransition(stIdle);
            toIdle.hasExitTime = true;
            toIdle.exitTime    = 0.95f;
            toIdle.duration    = 0f;
        }

        // AnyState → Parry
        var toParry = sm.AddAnyStateTransition(stParry);
        toParry.AddCondition(AnimatorConditionMode.If, 0, "Parry");
        toParry.duration = 0f; toParry.hasExitTime = false; toParry.canTransitionToSelf = false;

        EditorUtility.SetDirty(ctrl);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("✅ パリィアニメーション追加完了！");
    }

    // -------------------------------------------------------
    //  ヒットアニメーション追加（プレーヤー用パッチ）
    // -------------------------------------------------------
    [MenuItem("Tools/Samurai/ヒットアニメーション追加（プレーヤー）")]
    public static void PatchPlayerHurt()
    {
        string ctrlPath = $"{OutputPath}/SamuraiController.controller";
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ctrlPath);
        if (ctrl == null) { Debug.LogError("SamuraiController が見つかりません。"); return; }

        if (!ctrl.parameters.Any(p => p.name == "Hurt"))
            ctrl.AddParameter("Hurt", AnimatorControllerParameterType.Trigger);

        var sm = ctrl.layers[0].stateMachine;
        if (!sm.states.Any(cs => cs.state.name == "Hurt"))
        {
            var hurtClip = CreateClip("HURT", "Hurt", loop: false, fps: FPS);

            AnimatorState stIdle = null;
            foreach (var cs in sm.states)
                if (cs.state.name == "Idle") { stIdle = cs.state; break; }

            var stHurt = sm.AddState("Hurt", new Vector3(480, 270));
            stHurt.motion = hurtClip;
            stHurt.writeDefaultValues = true;

            // AnyState → Hurt
            var ah = sm.AddAnyStateTransition(stHurt);
            ah.AddCondition(AnimatorConditionMode.If, 0, "Hurt");
            ah.duration = 0f; ah.hasExitTime = false; ah.canTransitionToSelf = false;

            // Hurt → Idle（exitTime で自動復帰）
            if (stIdle != null)
            {
                var toIdle = stHurt.AddTransition(stIdle);
                toIdle.hasExitTime = true; toIdle.exitTime = 0.9f; toIdle.duration = 0f;
            }
        }

        EditorUtility.SetDirty(ctrl);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("✅ プレーヤーにヒットアニメーション追加完了！");
    }

    // -------------------------------------------------------
    //  死亡アニメーション対応パッチ（両キャラ）
    // -------------------------------------------------------
    [MenuItem("Tools/Samurai/死亡アニメーション追加（プレーヤー＆敵）")]
    public static void PatchDeath()
    {
        // ---- プレーヤー（サムライ）----
        PatchDeathToController(
            $"{OutputPath}/SamuraiController.controller",
            SpritePath, "DEATH",
            OutputPath, "Death");

        // ---- 敵（パンダ）----
        if (!AssetDatabase.IsValidFolder(EnemyOutPath))
            AssetDatabase.CreateFolder("Assets/Animations", "Enemy");
        PatchDeathToController(
            $"{EnemyOutPath}/PandaController.controller",
            PandaSpritePath, "DEATH",
            EnemyOutPath, "E_Death");

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("✅ 死亡アニメーション追加完了！");
    }

    static void PatchDeathToController(string ctrlPath, string spritePath,
        string spritePrefix, string outPath, string clipName)
    {
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ctrlPath);
        if (ctrl == null) { Debug.LogError($"Controller not found: {ctrlPath}"); return; }

        // Dead パラメーター追加
        if (!ctrl.parameters.Any(p => p.name == "Dead"))
            ctrl.AddParameter("Dead", AnimatorControllerParameterType.Bool);

        // すでに Death ステートがあればスキップ
        var sm = ctrl.layers[0].stateMachine;
        string stateName = "Death";
        if (sm.states.Any(cs => cs.state.name == stateName)) return;

        // Death クリップ生成
        var clip = CreateClipFrom(spritePath, spritePrefix, outPath, clipName, loop: false);
        if (clip == null) return;

        // Death ステート追加
        var stDeath = sm.AddState(stateName, new Vector3(480, 370));
        stDeath.motion = clip;
        stDeath.writeDefaultValues = true;

        // AnyState → Death（Dead=true、最優先）
        var t = sm.AddAnyStateTransition(stDeath);
        t.AddCondition(AnimatorConditionMode.If, 0, "Dead");
        t.duration = 0f; t.hasExitTime = false; t.canTransitionToSelf = false;

        EditorUtility.SetDirty(ctrl);
    }

    // -------------------------------------------------------
    //  フェイント対応パッチ（Attack1 の1・2・5コマ目のみ再生）
    // -------------------------------------------------------
    [MenuItem("Tools/Samurai/フェイント対応（Attack1の1・2コマ目＋ホールド）")]
    public static void PatchFeint()
    {
        string path = $"{OutputPath}/SamuraiController.controller";
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
        if (ctrl == null) { Debug.LogError("SamuraiController が見つかりません。"); return; }

        // Attack1 のスプライトから 1・2コマ目（index 0,1）だけ抽出、2コマ目を長く表示
        string texturePath = $"{SpritePath}/ATTACK 1.png";
        var sprites = AssetDatabase.LoadAllAssetsAtPath(texturePath)
            .OfType<Sprite>()
            .OrderBy(s => s.name)
            .ToArray();
        if (sprites.Length == 0) { Debug.LogError($"スプライトが見つかりません: {texturePath}"); return; }

        var feintClip = new AnimationClip { frameRate = FPS, name = "Feint" };
        var fs = AnimationUtility.GetAnimationClipSettings(feintClip);
        fs.loopTime = false;
        AnimationUtility.SetAnimationClipSettings(feintClip, fs);
        feintClip.wrapMode = WrapMode.ClampForever;

        // 1コマ目: 0s、2コマ目: 1/FPS 秒目から 0.35秒ホールド
        float holdTime = 0.35f;
        var keys = new ObjectReferenceKeyframe[]
        {
            new ObjectReferenceKeyframe { time = 0f,                   value = sprites[0] },
            new ObjectReferenceKeyframe { time = 1f / FPS,              value = sprites[1] },
            new ObjectReferenceKeyframe { time = 1f / FPS + holdTime,   value = sprites[1] },
        };
        var binding = EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite");
        AnimationUtility.SetObjectReferenceCurve(feintClip, binding, keys);

        string clipPath = $"{OutputPath}/Feint.anim";
        AssetDatabase.DeleteAsset(clipPath);
        AssetDatabase.CreateAsset(feintClip, clipPath);
        feintClip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);

        // Feint トリガーを追加（なければ）
        if (!ctrl.parameters.Any(p => p.name == "Feint"))
            ctrl.AddParameter("Feint", AnimatorControllerParameterType.Trigger);

        var sm = ctrl.layers[0].stateMachine;

        // 既存 Feint ステート・トランジションを削除して再作成
        foreach (var cs in sm.states.ToArray())
            if (cs.state.name == "Feint") { sm.RemoveState(cs.state); break; }
        foreach (var t in sm.anyStateTransitions.ToArray())
            if (t.destinationState != null && t.destinationState.name == "Feint")
                sm.RemoveAnyStateTransition(t);

        AnimatorState stIdle = null;
        foreach (var cs in sm.states)
            if (cs.state.name == "Idle") { stIdle = cs.state; break; }

        var stFeint = sm.AddState("Feint", new Vector3(680, 160));
        stFeint.motion            = feintClip;
        stFeint.writeDefaultValues = true;

        // Feint → Idle（クリップ終端まで再生したら戻る）
        if (stIdle != null)
        {
            var toIdle = stFeint.AddTransition(stIdle);
            toIdle.hasExitTime = true;
            toIdle.exitTime    = 0.95f;
            toIdle.duration    = 0f;
        }

        // AnyState → Feint
        var toFeint = sm.AddAnyStateTransition(stFeint);
        toFeint.AddCondition(AnimatorConditionMode.If, 0, "Feint");
        toFeint.duration = 0f; toFeint.hasExitTime = false; toFeint.canTransitionToSelf = false;

        EditorUtility.SetDirty(ctrl);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("✅ フェイント対応完了！ Attack1の1・2・5コマ目のみ再生します。");
    }

    // -------------------------------------------------------
    //  内部ヘルパー
    // -------------------------------------------------------
    static AnimationClip CreateClip(string spritePrefix, string clipName, bool loop, float fps)
    {
        string texturePath = $"{SpritePath}/{spritePrefix}.png";
        var sprites = AssetDatabase.LoadAllAssetsAtPath(texturePath)
            .OfType<Sprite>()
            .OrderBy(s => s.name)
            .ToArray();

        if (sprites.Length == 0)
        {
            Debug.LogError($"スプライトが見つかりません: {texturePath}");
            return null;
        }

        var clip = new AnimationClip { frameRate = fps };
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = loop;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        clip.wrapMode = loop ? WrapMode.Loop : WrapMode.ClampForever;

        var keys = new ObjectReferenceKeyframe[sprites.Length];
        for (int i = 0; i < sprites.Length; i++)
            keys[i] = new ObjectReferenceKeyframe { time = i / fps, value = sprites[i] };

        var binding = EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite");
        AnimationUtility.SetObjectReferenceCurve(clip, binding, keys);

        string savePath = $"{OutputPath}/{clipName}.anim";
        var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(savePath);
        if (existing != null) { EditorUtility.CopySerialized(clip, existing); EditorUtility.SetDirty(existing); }
        else AssetDatabase.CreateAsset(clip, savePath);

        return AssetDatabase.LoadAssetAtPath<AnimationClip>(savePath);
    }

    static void CreateController(AnimationClip idle, AnimationClip run,
        AnimationClip atk1, AnimationClip atk2, AnimationClip atk3, AnimationClip guard)
    {
        string path = $"{OutputPath}/SamuraiController.controller";
        AssetDatabase.DeleteAsset(path);
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);

        ctrl.AddParameter("Speed",        AnimatorControllerParameterType.Float);
        ctrl.AddParameter("AttackCombo",  AnimatorControllerParameterType.Int);
        ctrl.AddParameter("Guard",        AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("RunSpeedMult", AnimatorControllerParameterType.Float);

        // RunSpeedMult のデフォルトを 1 に設定
        foreach (var p in ctrl.parameters)
            if (p.name == "RunSpeedMult") { p.defaultFloat = 1f; break; }

        var root = ctrl.layers[0].stateMachine;

        var stIdle  = AddState(root, "Idle",    idle,  new Vector3(200, 50));
        var stRun   = AddState(root, "Run",     run,   new Vector3(200, 160));
        var stAtk1  = AddState(root, "Attack1", atk1,  new Vector3(480, 50));
        var stAtk2  = AddState(root, "Attack2", atk2,  new Vector3(680, 50));
        var stAtk3  = AddState(root, "Attack3", atk3,  new Vector3(880, 50));
        var stGuard = AddState(root, "Guard",   guard, new Vector3(200, 270));

        // Run ステートに RunSpeedMult を適用（後退で逆再生）
        stRun.speedParameterActive = true;
        stRun.speedParameter = "RunSpeedMult";

        root.defaultState = stIdle;

        // Idle ↔ Run
        AddTrans(stIdle, stRun,  "Speed", AnimatorConditionMode.Greater, 0.01f);
        AddTrans(stRun,  stIdle, "Speed", AnimatorConditionMode.Less,    0.01f);

        // AnyState → Guard
        var ag = root.AddAnyStateTransition(stGuard);
        ag.AddCondition(AnimatorConditionMode.If, 0, "Guard");
        ag.duration = 0f; ag.hasExitTime = false; ag.canTransitionToSelf = false;

        // Guard → Idle
        AddTrans(stGuard, stIdle, "Guard", AnimatorConditionMode.IfNot, 0);

        // AnyState → Attack1
        var aa = root.AddAnyStateTransition(stAtk1);
        aa.AddCondition(AnimatorConditionMode.Equals, 1, "AttackCombo");
        aa.duration = 0f; aa.hasExitTime = false; aa.canTransitionToSelf = false;

        // Attack1 → Attack2 / Idle
        AddTrans(stAtk1, stAtk2, "AttackCombo", AnimatorConditionMode.Equals, 2);
        AddTrans(stAtk1, stIdle, "AttackCombo", AnimatorConditionMode.Equals, 0);
        // Attack2 → Attack3 / Idle
        AddTrans(stAtk2, stAtk3, "AttackCombo", AnimatorConditionMode.Equals, 3);
        AddTrans(stAtk2, stIdle, "AttackCombo", AnimatorConditionMode.Equals, 0);
        // Attack3 → Idle
        AddTrans(stAtk3, stIdle, "AttackCombo", AnimatorConditionMode.Equals, 0);

        EditorUtility.SetDirty(ctrl);
    }

    static AnimatorState AddState(AnimatorStateMachine sm, string name, AnimationClip clip, Vector3 pos)
    {
        var s = sm.AddState(name, pos);
        s.motion = clip;
        s.writeDefaultValues = true;
        return s;
    }

    static void AddTrans(AnimatorState from, AnimatorState to, string param,
        AnimatorConditionMode mode, float threshold)
    {
        var t = from.AddTransition(to);
        t.AddCondition(mode, threshold, param);
        t.duration = 0f;
        t.hasExitTime = false;
    }
}
