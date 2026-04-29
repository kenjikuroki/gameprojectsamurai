using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.U2D.Sprites;
using UnityEngine;

/// <summary>
/// Executioner 2D Pixel Art を EnemyAI 対応敵キャラとしてセットアップするエディタツール。
/// Tools > Samurai > Executioner セットアップ から実行。
///
/// スプライト構成: IDLE / WALK / ATTACK 1 / ATTACK 2 / HURT / DEATH
/// 不足分の対応:
///   Guard   → IDLE で代替（ガード判定はコードで動く）
///   Attack3 → ATTACK 2 で代替
///   Parry   → ATTACK 2 逆再生で代替
///   Feint   → ATTACK 1 最初の2コマ＋ホールドで代替
/// </summary>
public class ExecutionerSetup
{
    const string SPRITE_PATH = "Assets/Samurai/Executioner 2D Pixel Art/Executioner 2D Pixel Art/Sprites";
    const string OUT_PATH    = "Assets/Animations/Executioner";
    const string PREFAB_PATH = "Assets/Animations/Executioner/ExecutionerEnemy.prefab";
    const float  FPS         = 12f;

    // -------------------------------------------------------
    //  メインエントリ
    // -------------------------------------------------------
    [MenuItem("Tools/Samurai/Executioner セットアップ（スライス＋アニメ＋Controller＋Prefab）")]
    public static void SetupAll()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Animations"))
            AssetDatabase.CreateFolder("Assets", "Animations");
        if (!AssetDatabase.IsValidFolder(OUT_PATH))
            AssetDatabase.CreateFolder("Assets/Animations", "Executioner");

        // 1. スプライトスライス
        SliceAllSprites();
        AssetDatabase.Refresh();

        // 2. アニメクリップ作成
        // ※ StartAssetEditing 中は LoadAllAssetsAtPath がスプライトを返さないため使わない
        AnimationClip idle, run, guard, atk1, atk2, atk3, hurt, dead;
        idle  = MakeClip("IDLE",     "EX_Idle",    loop: true);
        run   = MakeClip("WALK",     "EX_Run",     loop: true);   // WALK を Run に使用
        guard = MakeClip("IDLE",     "EX_Guard",   loop: true);   // DEFEND なし → IDLE 代替
        atk1  = MakeClip("ATTACK 1", "EX_Attack1", loop: false);
        atk2  = MakeClip("ATTACK 2", "EX_Attack2", loop: false);
        atk3  = MakeClip("ATTACK 2", "EX_Attack3", loop: false);  // ATTACK 3 なし → ATTACK 2 代替
        hurt  = MakeClip("HURT",     "EX_Hurt",    loop: false);
        dead  = MakeClip("DEATH",    "EX_Dead",    loop: false);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 3. AnimatorController 作成
        var ctrl = MakeController(idle, run, guard, atk1, atk2, atk3, hurt, dead);

        // 4. プレハブ作成
        MakePrefab(ctrl, idle);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"✅ Executioner セットアップ完了！ {OUT_PATH} を確認してください。");
        EditorUtility.DisplayDialog("完了",
            $"Executioner セットアップ完了！\n{OUT_PATH}\nを確認してください。", "OK");
    }

    // -------------------------------------------------------
    //  スプライトスライス
    // -------------------------------------------------------
    static readonly string[] SLICE_TARGETS = {
        "IDLE", "WALK", "ATTACK 1", "ATTACK 2", "HURT", "DEATH"
    };

    [MenuItem("Tools/Samurai/Executioner スプライトスライスのみ")]
    public static void SliceAllSprites()
    {
        int count = 0;
        foreach (var name in SLICE_TARGETS)
        {
            if (SliceSprite($"{SPRITE_PATH}/{name}.png")) count++;
        }
        AssetDatabase.Refresh();
        Debug.Log($"✅ Executioner スライス完了: {count} 枚");
    }

    static bool SliceSprite(string assetPath)
    {
        var imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (imp == null) { Debug.LogWarning($"[Executioner] 見つかりません: {assetPath}"); return false; }

        imp.spriteImportMode    = SpriteImportMode.Multiple;
        imp.spritePixelsPerUnit = 100f;
        imp.filterMode          = FilterMode.Point;
        imp.textureCompression  = TextureImporterCompression.Uncompressed;
        imp.mipmapEnabled       = false;
        imp.alphaIsTransparency = true;
        imp.isReadable          = true;
        imp.SaveAndReimport();

        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        if (tex == null) return false;

        string bn = System.IO.Path.GetFileNameWithoutExtension(assetPath);

        // Unity Automatic スライスと同等：不透明ピクセルの矩形領域を検出
        var pixels = tex.GetPixels32();
        int w = tex.width, h = tex.height;

        var visited = new bool[w * h];
        var detectedRects = new System.Collections.Generic.List<Rect>();

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                if (visited[y * w + x] || pixels[y * w + x].a <= 10) continue;

                // BFS で連続する不透明ピクセル領域を探す
                int minX = x, maxX = x, minY = y, maxY = y;
                var queue = new System.Collections.Generic.Queue<(int, int)>();
                queue.Enqueue((x, y));
                visited[y * w + x] = true;

                while (queue.Count > 0)
                {
                    var (cx, cy) = queue.Dequeue();
                    if (cx < minX) minX = cx; if (cx > maxX) maxX = cx;
                    if (cy < minY) minY = cy; if (cy > maxY) maxY = cy;

                    int[] dx = { 1, -1, 0, 0 };
                    int[] dy = { 0, 0, 1, -1 };
                    for (int d = 0; d < 4; d++)
                    {
                        int nx = cx + dx[d], ny = cy + dy[d];
                        if (nx < 0 || nx >= w || ny < 0 || ny >= h) continue;
                        if (visited[ny * w + nx] || pixels[ny * w + nx].a <= 10) continue;
                        visited[ny * w + nx] = true;
                        queue.Enqueue((nx, ny));
                    }
                }
                detectedRects.Add(new Rect(minX, minY, maxX - minX + 1, maxY - minY + 1));
            }
        }

        // 重なり合う矩形をマージ
        bool merged = true;
        while (merged)
        {
            merged = false;
            for (int i = 0; i < detectedRects.Count && !merged; i++)
            {
                for (int j = i + 1; j < detectedRects.Count && !merged; j++)
                {
                    if (detectedRects[i].Overlaps(detectedRects[j]))
                    {
                        float x0 = Mathf.Min(detectedRects[i].xMin, detectedRects[j].xMin);
                        float y0 = Mathf.Min(detectedRects[i].yMin, detectedRects[j].yMin);
                        float x1 = Mathf.Max(detectedRects[i].xMax, detectedRects[j].xMax);
                        float y1 = Mathf.Max(detectedRects[i].yMax, detectedRects[j].yMax);
                        detectedRects[i] = Rect.MinMaxRect(x0, y0, x1, y1);
                        detectedRects.RemoveAt(j);
                        merged = true;
                    }
                }
            }
        }

        // X 座標順にソート
        detectedRects.Sort((a, b) => a.x.CompareTo(b.x));

        if (detectedRects.Count == 0) { Debug.LogWarning($"[Executioner] フレーム未検出: {assetPath}"); return false; }

        var factory = new SpriteDataProviderFactories();
        factory.Init();
        var dp = factory.GetSpriteEditorDataProviderFromObject(imp);
        dp.InitSpriteEditorDataProvider();

        var rects = new SpriteRect[detectedRects.Count];
        for (int i = 0; i < detectedRects.Count; i++)
        {
            rects[i] = new SpriteRect
            {
                name      = $"{bn}_{i}",
                rect      = detectedRects[i],
                pivot     = new Vector2(0.5f, 0f),
                alignment = SpriteAlignment.BottomCenter,
            };
        }

        dp.SetSpriteRects(rects);
        dp.Apply();
        (dp.targetObject as AssetImporter)?.SaveAndReimport();
        Debug.Log($"[Executioner] スライス完了: {bn} ({detectedRects.Count}フレーム)");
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
            Debug.LogError($"[Executioner] スプライトなし: {texPath}　スライスが完了しているか確認してください。");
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

    /// <summary>Parry：ATTACK 2 を逆順再生（振り払い → 弾く動き）</summary>
    static AnimationClip MakeParryClip()
    {
        string texPath = $"{SPRITE_PATH}/ATTACK 2.png";
        var sprites = AssetDatabase.LoadAllAssetsAtPath(texPath)
            .OfType<Sprite>()
            .OrderBy(s => { int i = s.name.LastIndexOf('_'); return i >= 0 && int.TryParse(s.name[(i+1)..], out int n) ? n : 0; })
            .Reverse()
            .ToArray();

        if (sprites.Length == 0) return MakeClip("ATTACK 2", "EX_Parry", loop: false);

        var clip = new AnimationClip { frameRate = FPS, name = "EX_Parry" };
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = false;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        clip.wrapMode = WrapMode.ClampForever;

        var keys = new ObjectReferenceKeyframe[sprites.Length];
        for (int i = 0; i < sprites.Length; i++)
            keys[i] = new ObjectReferenceKeyframe { time = i / FPS, value = sprites[i] };

        var binding = EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite");
        AnimationUtility.SetObjectReferenceCurve(clip, binding, keys);

        string savePath = $"{OUT_PATH}/EX_Parry.anim";
        AssetDatabase.DeleteAsset(savePath);
        AssetDatabase.CreateAsset(clip, savePath);
        return AssetDatabase.LoadAssetAtPath<AnimationClip>(savePath);
    }

    /// <summary>Feint：ATTACK 1 の最初の2コマ＋ホールド（攻撃フリをして止める）</summary>
    static AnimationClip MakeFeintClip()
    {
        string texPath = $"{SPRITE_PATH}/ATTACK 1.png";
        var sprites = AssetDatabase.LoadAllAssetsAtPath(texPath)
            .OfType<Sprite>()
            .OrderBy(s => { int i = s.name.LastIndexOf('_'); return i >= 0 && int.TryParse(s.name[(i+1)..], out int n) ? n : 0; })
            .ToArray();

        if (sprites.Length < 2) return MakeClip("ATTACK 1", "EX_Feint", loop: false);

        var clip = new AnimationClip { frameRate = FPS, name = "EX_Feint" };
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = false;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        clip.wrapMode = WrapMode.ClampForever;

        float hold = 0.35f;
        var keys = new ObjectReferenceKeyframe[]
        {
            new() { time = 0f,              value = sprites[0] },
            new() { time = 1f / FPS,        value = sprites[1] },
            new() { time = 1f / FPS + hold, value = sprites[1] },
        };
        var binding = EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite");
        AnimationUtility.SetObjectReferenceCurve(clip, binding, keys);

        string savePath = $"{OUT_PATH}/EX_Feint.anim";
        AssetDatabase.DeleteAsset(savePath);
        AssetDatabase.CreateAsset(clip, savePath);
        return AssetDatabase.LoadAssetAtPath<AnimationClip>(savePath);
    }

    // -------------------------------------------------------
    //  AnimatorController 生成
    // -------------------------------------------------------
    static AnimatorController MakeController(
        AnimationClip idle, AnimationClip run,  AnimationClip guard,
        AnimationClip atk1, AnimationClip atk2, AnimationClip atk3,
        AnimationClip hurt, AnimationClip dead)
    {
        // Animator ウィンドウが開いていると DeleteAsset 後に NullReferenceException が出るため先に閉じる
        foreach (var w in Resources.FindObjectsOfTypeAll<EditorWindow>())
            if (w.GetType().Name == "AnimatorControllerTool") w.Close();

        string ctrlPath = $"{OUT_PATH}/ExecutionerController.controller";
        AssetDatabase.DeleteAsset(ctrlPath);
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ctrlPath);

        ctrl.AddParameter("Speed",        AnimatorControllerParameterType.Float);
        ctrl.AddParameter("RunSpeedMult", AnimatorControllerParameterType.Float);
        ctrl.AddParameter("AttackCombo",  AnimatorControllerParameterType.Int);
        ctrl.AddParameter("Guard",        AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("Hurt",         AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Dead",         AnimatorControllerParameterType.Bool);
        var sm = ctrl.layers[0].stateMachine;

        var sIdle  = St(sm, "Idle",    idle,  new Vector3(200,  50), isDefault: true);
        var sRun   = St(sm, "Run",     run,   new Vector3(200, 160));
        var sGuard = St(sm, "Guard",   guard, new Vector3(200, 270));
        var sAtk1  = St(sm, "Attack1", atk1,  new Vector3(480,  50));
        var sAtk2  = St(sm, "Attack2", atk2,  new Vector3(680,  50));
        var sAtk3  = St(sm, "Attack3", atk3,  new Vector3(880,  50));
        var sHurt  = St(sm, "Hurt",    hurt,  new Vector3(480, 270));
        var sDead  = St(sm, "Dead",    dead,  new Vector3(480, 370));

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

        // Hurt / Dead（AnyState）
        TrAny(sm, sHurt, "Hurt", AnimatorConditionMode.If, 0);
        TrAny(sm, sDead, "Dead", AnimatorConditionMode.If, 0);

        // 終端 → Idle 復帰
        TrExit(sHurt, sIdle);

        EditorUtility.SetDirty(ctrl);
        AssetDatabase.SaveAssets();
        Debug.Log($"✅ ExecutionerController 生成: {ctrlPath}");
        return ctrl;
    }

    // -------------------------------------------------------
    //  プレハブ生成
    // -------------------------------------------------------
    static void MakePrefab(AnimatorController ctrl, AnimationClip idleClip)
    {
        var go = new GameObject("ExecutionerEnemy");

        var sr = go.AddComponent<SpriteRenderer>();
        if (idleClip != null)
        {
            var binding = EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite");
            var keys    = AnimationUtility.GetObjectReferenceCurve(idleClip, binding);
            if (keys != null && keys.Length > 0)
                sr.sprite = keys[0].value as Sprite;
        }

        var anim = go.AddComponent<Animator>();
        anim.runtimeAnimatorController = ctrl;

        var rb = go.AddComponent<Rigidbody2D>();
        rb.gravityScale = 1f;
        rb.constraints  = RigidbodyConstraints2D.FreezeRotation;
        rb.mass         = 100f;

        var col = go.AddComponent<CapsuleCollider2D>();
        col.size   = new Vector2(0.5f, 1.4f);
        col.offset = new Vector2(0f, 0.7f);

        var ai = go.AddComponent<EnemyAI>();
        var so = new SerializedObject(ai);
        var prop = so.FindProperty("spriteDefaultFacingRight");
        if (prop != null) { prop.boolValue = true; so.ApplyModifiedProperties(); }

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

    static void TrExit(AnimatorState from, AnimatorState to)
    {
        var t = from.AddTransition(to);
        t.hasExitTime = true; t.exitTime = 0.95f; t.duration = 0f;
    }
}
