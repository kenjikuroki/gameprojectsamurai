using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.U2D.Sprites;
using UnityEngine;

/// <summary>
/// FULL_Samurai 2D Pixel Art v1.2 を EnemyAI 対応敵キャラとしてセットアップするエディタツール。
/// Tools > Samurai > FULL_Samurai セットアップ から実行。
/// </summary>
public class FullSamuraiSetup
{
    const string SPRITE_PATH = "Assets/Samurai/FULL_Samurai 2D Pixel Art v1.2/FULL_Samurai 2D Pixel Art v1.2/Sprites";
    const string OUT_PATH    = "Assets/Animations/FullSamurai";
    const string PREFAB_PATH = "Assets/Animations/FullSamurai/FullSamuraiEnemy.prefab";
    const float  FPS         = 12f;

    // -------------------------------------------------------
    //  メインエントリ
    // -------------------------------------------------------
    [MenuItem("Tools/Samurai/FULL_Samurai セットアップ（スライス＋アニメ＋Controller＋Prefab）")]
    public static void SetupAll()
    {
        // 出力フォルダ作成
        if (!AssetDatabase.IsValidFolder("Assets/Animations"))
            AssetDatabase.CreateFolder("Assets", "Animations");
        if (!AssetDatabase.IsValidFolder(OUT_PATH))
            AssetDatabase.CreateFolder("Assets/Animations", "FullSamurai");

        // 1. スプライトスライス
        SliceAllSprites();
        AssetDatabase.Refresh();

        // 2. アニメクリップ作成
        // ※ StartAssetEditing 中は LoadAllAssetsAtPath がスプライトを返さないため使わない
        AnimationClip idle, run, guard, atk1, atk2, atk3, hurt, dead, parry, feint;
        idle  = MakeClip("IDLE",           "FS_Idle",    loop: true);
        run   = MakeClip("RUN",            "FS_Run",     loop: true);
        guard = MakeClip("DEFEND",         "FS_Guard",   loop: true);
        atk1  = MakeClip("ATTACK 1",       "FS_Attack1", loop: false);
        atk2  = MakeClip("ATTACK 2",       "FS_Attack2", loop: false);
        atk3  = MakeClip("ATTACK 3",       "FS_Attack3", loop: false);
        hurt  = MakeClip("HURT",           "FS_Hurt",    loop: false);
        dead  = MakeClip("DEATH",          "FS_Dead",    loop: false);
        parry = MakeClip("SPECIAL ATTACK", "FS_Parry",   loop: false);
        feint = MakeFeintClip();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 3. AnimatorController 作成
        var ctrl = MakeController(idle, run, guard, atk1, atk2, atk3, hurt, dead, parry, feint);

        // 4. プレハブ作成
        MakePrefab(ctrl, idle);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"✅ FULL_Samurai セットアップ完了！ {OUT_PATH} を確認してください。");
        EditorUtility.DisplayDialog("完了",
            $"FULL_Samurai セットアップ完了！\n{OUT_PATH}\nを確認してください。", "OK");
    }

    // -------------------------------------------------------
    //  スプライトスライス（96×96、Point Filter）
    // -------------------------------------------------------
    static readonly string[] SLICE_TARGETS = {
        "IDLE", "RUN", "WALK", "DEFEND",
        "ATTACK 1", "ATTACK 2", "ATTACK 3",
        "HURT", "DEATH", "SPECIAL ATTACK", "DASH",
    };

    // -------------------------------------------------------
    //  Parry / Feint ステート復元
    // -------------------------------------------------------
    [MenuItem("Tools/Samurai/【修復】プレイヤー Parry・Feint ステートを復元")]
    public static void RepairParryFeint()
    {
        // SamuraiController と FullSamuraiController の両方を修復
        string[] ctrlPaths = {
            "Assets/Animations/SamuraiController.controller",
            "Assets/Animations/FullSamurai/FullSamuraiController.controller",
        };

        const string PLAYER_PATH = "Assets/Animations/Player";
        var parryClip = AssetDatabase.LoadAssetAtPath<AnimationClip>($"{PLAYER_PATH}/Parry.anim")
                     ?? AssetDatabase.LoadAssetAtPath<AnimationClip>($"{OUT_PATH}/FS_Parry.anim");
        var feintClip = AssetDatabase.LoadAssetAtPath<AnimationClip>($"{PLAYER_PATH}/Feint.anim")
                     ?? AssetDatabase.LoadAssetAtPath<AnimationClip>($"{OUT_PATH}/FS_Feint.anim");
        var deathClip = AssetDatabase.LoadAssetAtPath<AnimationClip>($"{PLAYER_PATH}/Death.anim")
                     ?? AssetDatabase.LoadAssetAtPath<AnimationClip>($"{OUT_PATH}/FS_Dead.anim");

        if (parryClip == null || feintClip == null)
        {
            EditorUtility.DisplayDialog("エラー",
                "Parry.anim / Feint.anim が見つかりません。", "OK");
            return;
        }

        int fixed_ = 0;
        foreach (var ctrlPath in ctrlPaths)
        {
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ctrlPath);
            if (ctrl == null) continue;

            var sm = ctrl.layers[0].stateMachine;

            // Idle ステートを取得
            AnimatorState idleState = null;
            foreach (var cs in sm.states)
                if (cs.state.name == "Idle") { idleState = cs.state; break; }

            // Parry パラメータ追加
            if (!ctrl.parameters.Any(p => p.name == "Parry"))
                ctrl.AddParameter("Parry", AnimatorControllerParameterType.Trigger);
            if (!ctrl.parameters.Any(p => p.name == "Feint"))
                ctrl.AddParameter("Feint", AnimatorControllerParameterType.Trigger);

            // Parry ステート
            AnimatorState sParry = null;
            foreach (var cs in sm.states)
                if (cs.state.name == "Parry") { sParry = cs.state; break; }
            if (sParry == null)
            {
                sParry = sm.AddState("Parry", new Vector3(680, 270));
                var tAny = sm.AddAnyStateTransition(sParry);
                tAny.AddCondition(AnimatorConditionMode.If, 0, "Parry");
                tAny.duration = 0f; tAny.hasExitTime = false; tAny.canTransitionToSelf = false;
                if (idleState != null) { var t = sParry.AddTransition(idleState); t.hasExitTime = true; t.exitTime = 0.95f; t.duration = 0f; }
            }
            sParry.motion = parryClip;
            sParry.writeDefaultValues = true;

            // Feint ステート
            AnimatorState sFeint = null;
            foreach (var cs in sm.states)
                if (cs.state.name == "Feint") { sFeint = cs.state; break; }
            if (sFeint == null)
            {
                sFeint = sm.AddState("Feint", new Vector3(680, 160));
                var tAny = sm.AddAnyStateTransition(sFeint);
                tAny.AddCondition(AnimatorConditionMode.If, 0, "Feint");
                tAny.duration = 0f; tAny.hasExitTime = false; tAny.canTransitionToSelf = false;
                if (idleState != null) { var t = sFeint.AddTransition(idleState); t.hasExitTime = true; t.exitTime = 0.95f; t.duration = 0f; }
            }
            sFeint.motion = feintClip;
            sFeint.writeDefaultValues = true;

            // Dead ステート
            if (deathClip != null)
            {
                AnimatorState sDead = null;
                foreach (var cs in sm.states)
                    if (cs.state.name == "Dead") { sDead = cs.state; break; }
                if (sDead == null)
                {
                    sDead = sm.AddState("Dead", new Vector3(680, 370));
                    if (!ctrl.parameters.Any(p => p.name == "Dead"))
                        ctrl.AddParameter("Dead", AnimatorControllerParameterType.Bool);
                    var tAny = sm.AddAnyStateTransition(sDead);
                    tAny.AddCondition(AnimatorConditionMode.If, 0, "Dead");
                    tAny.duration = 0f; tAny.hasExitTime = false; tAny.canTransitionToSelf = false;
                }
                sDead.motion = deathClip;
                sDead.writeDefaultValues = true;
            }

            EditorUtility.SetDirty(ctrl);
            fixed_++;
            Debug.Log($"[FullSamurai] Parry/Feint/Dead 復元: {ctrlPath}");
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        EditorUtility.DisplayDialog("完了",
            $"Parry・Feint ステートを {fixed_} 個のコントローラーに復元しました。\n\n" +
            "・FS_Parry.anim\n・FS_Feint.anim\n\nが割り当てられています。", "OK");
    }

    [MenuItem("Tools/Samurai/FULL_Samurai スプライトスライスのみ")]
    public static void SliceAllSprites()
    {
        int count = 0;
        foreach (var name in SLICE_TARGETS)
        {
            string path = $"{SPRITE_PATH}/{name}.png";
            if (SliceSprite(path)) count++;
        }
        AssetDatabase.Refresh();
        Debug.Log($"✅ FULL_Samurai スライス完了: {count} 枚");
    }

    static bool SliceSprite(string assetPath)
    {
        var imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (imp == null) { Debug.LogWarning($"[FullSamurai] 見つかりません: {assetPath}"); return false; }

        imp.spriteImportMode    = SpriteImportMode.Multiple;
        imp.spritePixelsPerUnit = 96;
        imp.filterMode          = FilterMode.Point;
        imp.textureCompression  = TextureImporterCompression.Uncompressed;
        imp.mipmapEnabled       = false;
        imp.alphaIsTransparency = true;
        imp.isReadable          = true;
        imp.SaveAndReimport();   // サイズ取得のため先に適用

        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        if (tex == null) return false;

        int cols  = tex.width / 96;
        string bn = System.IO.Path.GetFileNameWithoutExtension(assetPath);

        // Unity 6 対応: ISpriteEditorDataProvider を使ってスプライトを分割
        var factory = new SpriteDataProviderFactories();
        factory.Init();
        var dataProvider = factory.GetSpriteEditorDataProviderFromObject(imp);
        dataProvider.InitSpriteEditorDataProvider();

        var rects = new SpriteRect[cols];
        for (int c = 0; c < cols; c++)
        {
            rects[c] = new SpriteRect
            {
                name      = $"{bn}_{c}",
                rect      = new Rect(c * 96, 0, 96, 96),
                pivot     = new Vector2(0.5f, 0f),
                alignment = SpriteAlignment.BottomCenter,
            };
        }
        dataProvider.SetSpriteRects(rects);
        dataProvider.Apply();
        (dataProvider.targetObject as AssetImporter)?.SaveAndReimport();
        return true;
    }

    // -------------------------------------------------------
    //  アニメクリップ生成（汎用）
    // -------------------------------------------------------
    static AnimationClip MakeClip(string spriteFile, string clipName, bool loop)
    {
        string texPath = $"{SPRITE_PATH}/{spriteFile}.png";
        var sprites = AssetDatabase.LoadAllAssetsAtPath(texPath)
            .OfType<Sprite>()
            .OrderBy(s =>
            {
                int idx = s.name.LastIndexOf('_');
                return idx >= 0 && int.TryParse(s.name[(idx + 1)..], out int n) ? n : 0;
            })
            .ToArray();

        if (sprites.Length == 0)
        {
            Debug.LogError($"[FullSamurai] スプライトが見つかりません: {texPath}\nスライスが先に完了しているか確認してください。");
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

        string savePath = $"{OUT_PATH}/{clipName}.anim";
        AssetDatabase.DeleteAsset(savePath);
        AssetDatabase.CreateAsset(clip, savePath);
        return AssetDatabase.LoadAssetAtPath<AnimationClip>(savePath);
    }

    /// <summary>フェイント：DASH の最初の2コマ + ホールド</summary>
    static AnimationClip MakeFeintClip()
    {
        string texPath = $"{SPRITE_PATH}/DASH.png";
        var sprites = AssetDatabase.LoadAllAssetsAtPath(texPath)
            .OfType<Sprite>()
            .OrderBy(s =>
            {
                int idx = s.name.LastIndexOf('_');
                return idx >= 0 && int.TryParse(s.name[(idx + 1)..], out int n) ? n : 0;
            })
            .ToArray();

        if (sprites.Length < 2)
        {
            Debug.LogWarning("[FullSamurai] DASH スプライトが不足。IDLE の最初の2コマで代替します。");
            texPath = $"{SPRITE_PATH}/IDLE.png";
            sprites = AssetDatabase.LoadAllAssetsAtPath(texPath)
                .OfType<Sprite>()
                .OrderBy(s => { int i = s.name.LastIndexOf('_'); return i >= 0 && int.TryParse(s.name[(i+1)..], out int n) ? n : 0; })
                .ToArray();
        }

        var clip = new AnimationClip { frameRate = FPS, name = "FS_Feint" };
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = false;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        clip.wrapMode = WrapMode.ClampForever;

        float hold = 0.35f;
        var keys = new ObjectReferenceKeyframe[]
        {
            new() { time = 0f,              value = sprites[0] },
            new() { time = 1f / FPS,        value = sprites[Mathf.Min(1, sprites.Length - 1)] },
            new() { time = 1f / FPS + hold, value = sprites[Mathf.Min(1, sprites.Length - 1)] },
        };
        var binding = EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite");
        AnimationUtility.SetObjectReferenceCurve(clip, binding, keys);

        string savePath = $"{OUT_PATH}/FS_Feint.anim";
        AssetDatabase.DeleteAsset(savePath);
        AssetDatabase.CreateAsset(clip, savePath);
        return AssetDatabase.LoadAssetAtPath<AnimationClip>(savePath);
    }

    // -------------------------------------------------------
    //  AnimatorController 生成
    //  EnemyAI が使うパラメータ・ステート名をすべて含む
    // -------------------------------------------------------
    static AnimatorController MakeController(
        AnimationClip idle, AnimationClip run, AnimationClip guard,
        AnimationClip atk1, AnimationClip atk2, AnimationClip atk3,
        AnimationClip hurt, AnimationClip dead,
        AnimationClip parry, AnimationClip feint)
    {
        // Animator ウィンドウが開いていると DeleteAsset 後に NullReferenceException が出るため先に閉じる
        foreach (var w in Resources.FindObjectsOfTypeAll<EditorWindow>())
            if (w.GetType().Name == "AnimatorControllerTool") w.Close();

        string ctrlPath = $"{OUT_PATH}/FullSamuraiController.controller";
        AssetDatabase.DeleteAsset(ctrlPath);
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ctrlPath);

        // パラメータ（EnemyAI と名前を完全一致させる）
        ctrl.AddParameter("Speed",        AnimatorControllerParameterType.Float);
        ctrl.AddParameter("RunSpeedMult", AnimatorControllerParameterType.Float);
        ctrl.AddParameter("AttackCombo",  AnimatorControllerParameterType.Int);
        ctrl.AddParameter("Guard",        AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("Hurt",         AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Dead",         AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("Parry",        AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Feint",        AnimatorControllerParameterType.Trigger);

        var sm = ctrl.layers[0].stateMachine;

        // ステート配置
        var sIdle  = St(sm, "Idle",    idle,  new Vector3(200,  50), isDefault: true);
        var sRun   = St(sm, "Run",     run,   new Vector3(200, 160));
        var sGuard = St(sm, "Guard",   guard, new Vector3(200, 270));
        var sAtk1  = St(sm, "Attack1", atk1,  new Vector3(480,  50));
        var sAtk2  = St(sm, "Attack2", atk2,  new Vector3(680,  50));
        var sAtk3  = St(sm, "Attack3", atk3,  new Vector3(880,  50));
        var sHurt  = St(sm, "Hurt",    hurt,  new Vector3(480, 270));
        var sDead  = St(sm, "Dead",    dead,  new Vector3(480, 370));
        var sParry = St(sm, "Parry",   parry, new Vector3(680, 270));
        var sFeint = St(sm, "Feint",   feint, new Vector3(680, 160));

        // Run ステートに RunSpeedMult（後退で逆再生）
        sRun.speedParameterActive = true;
        sRun.speedParameter       = "RunSpeedMult";

        // ---- 遷移 ----

        // Idle ↔ Run
        Tr(sIdle, sRun,  "Speed",  AnimatorConditionMode.Greater, 0.01f);
        Tr(sRun,  sIdle, "Speed",  AnimatorConditionMode.Less,    0.01f);

        // AnyState → Guard（canTransitionToSelf=false でループ防止）
        TrAny(sm, sGuard, "Guard", AnimatorConditionMode.If,    0);
        Tr(sGuard, sIdle, "Guard", AnimatorConditionMode.IfNot, 0);

        // AnyState → Attack1（どの状態からでも攻撃開始）
        TrAny(sm, sAtk1, "AttackCombo", AnimatorConditionMode.Equals, 1);
        // Attack1 → Attack2 → Attack3（連撃）
        Tr(sAtk1, sAtk2, "AttackCombo", AnimatorConditionMode.Equals, 2);
        Tr(sAtk2, sAtk3, "AttackCombo", AnimatorConditionMode.Equals, 3);
        // Attack → Idle（AttackCombo=0 で終了）
        Tr(sAtk1, sIdle, "AttackCombo", AnimatorConditionMode.Equals, 0);
        Tr(sAtk2, sIdle, "AttackCombo", AnimatorConditionMode.Equals, 0);
        Tr(sAtk3, sIdle, "AttackCombo", AnimatorConditionMode.Equals, 0);

        // AnyState → Hurt / Dead / Parry / Feint
        TrAny(sm, sHurt,  "Hurt",  AnimatorConditionMode.If, 0);
        TrAny(sm, sDead,  "Dead",  AnimatorConditionMode.If, 0);
        TrAny(sm, sParry, "Parry", AnimatorConditionMode.If, 0);
        TrAny(sm, sFeint, "Feint", AnimatorConditionMode.If, 0);

        // Hurt / Parry / Feint → Idle（アニメ終端で自動復帰）
        TrExit(sHurt,  sIdle);
        TrExit(sParry, sIdle);
        TrExit(sFeint, sIdle);
        // Dead は終端のみ（ループしない、Idle には戻らない）

        EditorUtility.SetDirty(ctrl);
        AssetDatabase.SaveAssets();
        Debug.Log($"✅ FullSamuraiController 生成完了: {ctrlPath}");
        return ctrl;
    }

    // -------------------------------------------------------
    //  プレハブ生成
    // -------------------------------------------------------
    static void MakePrefab(AnimatorController ctrl, AnimationClip idleClip)
    {
        var go = new GameObject("FullSamuraiEnemy");

        // SpriteRenderer（Idle 最初のフレームをデフォルトスプライトに）
        var sr = go.AddComponent<SpriteRenderer>();
        if (idleClip != null)
        {
            var binding = EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite");
            var keys    = AnimationUtility.GetObjectReferenceCurve(idleClip, binding);
            if (keys != null && keys.Length > 0)
                sr.sprite = keys[0].value as Sprite;
        }

        // Animator
        var anim = go.AddComponent<Animator>();
        anim.runtimeAnimatorController = ctrl;

        // Rigidbody2D
        var rb = go.AddComponent<Rigidbody2D>();
        rb.gravityScale = 1f;
        rb.constraints  = RigidbodyConstraints2D.FreezeRotation;
        rb.mass         = 100f;   // 押されないよう重く

        // CapsuleCollider2D（サイズは後で調整）
        var col = go.AddComponent<CapsuleCollider2D>();
        col.size   = new Vector2(0.5f, 1.4f);
        col.offset = new Vector2(0f, 0.7f);

        // EnemyAI
        var ai = go.AddComponent<EnemyAI>();

        // spriteDefaultFacingRight を Serialized 経由でセット
        // FULL_Samurai は右向きデフォルトのため true
        // ※ 実際のスプライトを見て合わない場合は Inspector で変更してください
        var so = new SerializedObject(ai);
        var prop = so.FindProperty("spriteDefaultFacingRight");
        if (prop != null) { prop.boolValue = true; so.ApplyModifiedProperties(); }

        // プレハブ保存
        PrefabUtility.SaveAsPrefabAsset(go, PREFAB_PATH);
        Object.DestroyImmediate(go);
        Debug.Log($"✅ プレハブ作成: {PREFAB_PATH}");
    }

    // -------------------------------------------------------
    //  内部ヘルパー
    // -------------------------------------------------------
    static AnimatorState St(AnimatorStateMachine sm, string name, AnimationClip clip,
        Vector3 pos, bool isDefault = false)
    {
        var s = sm.AddState(name, pos);
        if (clip != null) s.motion = clip;
        s.writeDefaultValues = true;
        if (isDefault) sm.defaultState = s;
        return s;
    }

    static void Tr(AnimatorState from, AnimatorState to, string param,
        AnimatorConditionMode mode, float threshold)
    {
        var t = from.AddTransition(to);
        t.AddCondition(mode, threshold, param);
        t.duration = 0f; t.hasExitTime = false;
    }

    static void TrAny(AnimatorStateMachine sm, AnimatorState to, string param,
        AnimatorConditionMode mode, float threshold)
    {
        var t = sm.AddAnyStateTransition(to);
        t.AddCondition(mode, threshold, param);
        t.duration = 0f; t.hasExitTime = false; t.canTransitionToSelf = false;
    }

    /// <summary>exitTime=0.95 で自動的に Idle へ戻る遷移</summary>
    static void TrExit(AnimatorState from, AnimatorState to)
    {
        var t = from.AddTransition(to);
        t.hasExitTime = true; t.exitTime = 0.95f; t.duration = 0f;
    }
}
