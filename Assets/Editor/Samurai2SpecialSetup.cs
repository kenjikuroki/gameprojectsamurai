using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.U2D.Sprites;
using UnityEngine;

/// <summary>
/// Samurai2（Samurai #2 2D Pixel Art）に
/// DASH / DASH ATTACK / THROW（手裏剣）を追加するエディタツール。
///
/// Tools > Samurai2 > DASH・THROW セットアップ から実行。
///
/// 実行後に生成される DustEffect.prefab / Shuriken.prefab を
/// シーン上の Samurai2 敵の EnemyAI Inspector
/// → [Dust Effect Prefab] / [Shuriken Prefab] にドラッグしてください。
/// </summary>
public class Samurai2SpecialSetup
{
    // ---- パス定数 ----
    const string SPRITE_BASE = "Assets/Samurai/Samurai #2 2D Pixel Art/Samurai #2 2D Pixel Art/Sprites";
    const string OUT_PATH    = "Assets/Animations/Samurai2";
    const string CTRL_PATH   = "Assets/Animations/Samurai2/PandaController.controller";
    const float  FPS         = 12f;
    const float  PPU         = 100f;

    // ---- ピボット一括修正 ----
    [MenuItem("Tools/Samurai2/ピボット修正（Idle基準で全スプライトを統一）")]
    public static void RepairAllPivots()
    {
        // IDLE を基準スプライトとして足元Y座標を取得
        string refPath = $"{SPRITE_BASE}/IDLE.png";
        var refSprites = AssetDatabase.LoadAllAssetsAtPath(refPath).OfType<Sprite>().ToArray();
        if (refSprites.Length == 0)
        {
            EditorUtility.DisplayDialog("エラー", $"基準スプライト IDLE.png が見つかりません:\n{refPath}", "OK");
            return;
        }
        var refSprite  = refSprites[0];
        // Sprite.pivot.y はピクセル単位（正規化ではない）
        float pivotAbsY = refSprite.rect.y + refSprite.pivot.y;
        Debug.Log($"[Samurai2Pivot] 基準 pivot abs Y = {pivotAbsY:F2}px  ({refSprite.name})");

        // 修正対象スプライトシート（IDLE・RUN 以外すべて）
        string[] targets = {
            "ATTACK 1", "ATTACK 2", "ATTACK 3",
            "GUARD", "HURT", "DEATH",
            "DASH", "DASH ATTACK", "THROW",
        };

        int fixed_ = 0, skipped = 0;
        foreach (var name in targets)
        {
            string path = $"{SPRITE_BASE}/{name}.png";
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(path) == null)
            {
                Debug.LogWarning($"[Samurai2Pivot] 見つかりません: {path}");
                skipped++;
                continue;
            }
            ApplyAbsolutePivotY(path, pivotAbsY);
            fixed_++;
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        EditorUtility.DisplayDialog("完了",
            $"ピボット修正完了\n修正: {fixed_} シート / スキップ: {skipped} シート\n\n基準 foot Y = {pivotAbsY:F2}px", "OK");
    }

    // ピボットのみを上書き（スライスはしない）
    static void ApplyAbsolutePivotY(string assetPath, float pivotAbsY)
    {
        var imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (imp == null) { Debug.LogWarning($"[Samurai2Pivot] importer なし: {assetPath}"); return; }

        var factory = new SpriteDataProviderFactories();
        factory.Init();
        var dp = factory.GetSpriteEditorDataProviderFromObject(imp);
        dp.InitSpriteEditorDataProvider();

        var rects = dp.GetSpriteRects();
        if (rects == null || rects.Length == 0)
        {
            Debug.LogWarning($"[Samurai2Pivot] スプライトなし: {assetPath}");
            return;
        }

        foreach (var r in rects)
        {
            float py = r.rect.height > 0
                ? Mathf.Clamp01((pivotAbsY - r.rect.y) / r.rect.height)
                : 0.5f;
            r.pivot    = new Vector2(0.5f, py);
            r.alignment = SpriteAlignment.Custom;
        }

        dp.SetSpriteRects(rects);
        dp.Apply();
        (dp.targetObject as AssetImporter)?.SaveAndReimport();
        Debug.Log($"[Samurai2Pivot] 修正完了: {System.IO.Path.GetFileNameWithoutExtension(assetPath)} ({rects.Length}コマ)");
    }

    // ---- パリィアニメ作成 ----
    [MenuItem("Tools/Samurai2/パリィアニメ作成（ATTACK1の1,2,5コマ）")]
    public static void SetupParry()
    {
        // ATTACK 1 スプライトを読み込む（スペースあり・なし両対応）
        string[] candidates = {
            $"{SPRITE_BASE}/ATTACK 1.png",
            $"{SPRITE_BASE}/ATTACK1.png",
        };
        Sprite[] allSprites = null;
        string foundPath = null;
        foreach (var p in candidates)
        {
            var loaded = AssetDatabase.LoadAllAssetsAtPath(p)
                .OfType<Sprite>()
                .OrderBy(s => { int i = s.name.LastIndexOf('_'); return i >= 0 && int.TryParse(s.name[(i+1)..], out int n) ? n : 0; })
                .ToArray();
            if (loaded.Length > 0) { allSprites = loaded; foundPath = p; break; }
        }

        if (allSprites == null || allSprites.Length == 0)
        {
            Debug.LogError("[Samurai2Special] ATTACK 1 スプライトが見つかりません");
            EditorUtility.DisplayDialog("エラー", "ATTACK 1.png / ATTACK1.png のスプライトが見つかりません。\nスライス済みか確認してください。", "OK");
            return;
        }

        // 1コマ目=index0, 2コマ目=index1, 5コマ目=index4
        int[] indices = { 0, 1, 4 };
        var selected = indices.Where(i => i < allSprites.Length).Select(i => allSprites[i]).ToArray();
        if (selected.Length == 0)
        {
            Debug.LogError("[Samurai2Special] 指定フレームが範囲外です");
            return;
        }

        var clip     = new AnimationClip { frameRate = FPS, name = "S2_Parry" };
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = false;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        clip.wrapMode = WrapMode.ClampForever;

        var keys = new ObjectReferenceKeyframe[selected.Length];
        for (int i = 0; i < selected.Length; i++)
            keys[i] = new ObjectReferenceKeyframe { time = i / FPS, value = selected[i] };

        AnimationUtility.SetObjectReferenceCurve(
            clip,
            EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite"),
            keys);

        string savePath = $"{OUT_PATH}/S2_Parry.anim";
        AssetDatabase.DeleteAsset(savePath);
        AssetDatabase.CreateAsset(clip, savePath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log($"[Samurai2Special] S2_Parry 作成: {savePath}  スプライト={string.Join(", ", selected.Select(s => s.name))}");
        EditorUtility.DisplayDialog("完了",
            $"S2_Parry.anim を作成しました。\n場所: {savePath}\n\n使用フレーム:\n" +
            string.Join("\n", selected.Select(s => $"  {s.name}")),
            "OK");
    }

    // ---- フェイントアニメ作成 ----
    [MenuItem("Tools/Samurai2/フェイントアニメ作成（ATTACK1の1,2コマ・2を3コマ保持）")]
    public static void SetupFeint()
    {
        // ATTACK 1 スプライトを読み込む
        string[] candidates = {
            $"{SPRITE_BASE}/ATTACK 1.png",
            $"{SPRITE_BASE}/ATTACK1.png",
        };
        Sprite[] allSprites = null;
        foreach (var p in candidates)
        {
            var loaded = AssetDatabase.LoadAllAssetsAtPath(p)
                .OfType<Sprite>()
                .OrderBy(s => { int i = s.name.LastIndexOf('_'); return i >= 0 && int.TryParse(s.name[(i+1)..], out int n) ? n : 0; })
                .ToArray();
            if (loaded.Length > 0) { allSprites = loaded; break; }
        }

        if (allSprites == null || allSprites.Length < 2)
        {
            Debug.LogError("[Samurai2Special] ATTACK 1 スプライトが不足しています（2枚以上必要）");
            EditorUtility.DisplayDialog("エラー", "ATTACK 1のスプライトが見つかりません。スライス済みか確認してください。", "OK");
            return;
        }

        var sp0 = allSprites[0]; // 1コマ目（×1）
        var sp1 = allSprites[1]; // 2コマ目（×3）

        // 1→2→2→2 のタイミングで明示的にキーフレームを配置
        // t=0/12 : sp0（1コマ分）
        // t=1/12 : sp1
        // t=2/12 : sp1
        // t=3/12 : sp1（ここが最終フレーム→クリップ長=3/12s）
        var keys = new ObjectReferenceKeyframe[]
        {
            new ObjectReferenceKeyframe { time = 0f / FPS, value = sp0 },
            new ObjectReferenceKeyframe { time = 1f / FPS, value = sp1 },
            new ObjectReferenceKeyframe { time = 2f / FPS, value = sp1 },
            new ObjectReferenceKeyframe { time = 3f / FPS, value = sp1 },
        };

        var clip     = new AnimationClip { frameRate = FPS, name = "S2_Feint" };
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = false;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        clip.wrapMode = WrapMode.ClampForever;

        AnimationUtility.SetObjectReferenceCurve(
            clip,
            EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite"),
            keys);

        string savePath = $"{OUT_PATH}/S2_Feint.anim";
        AssetDatabase.DeleteAsset(savePath);
        AssetDatabase.CreateAsset(clip, savePath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log($"[Samurai2Special] S2_Feint 作成: {savePath}  ({sp0.name} ×1 → {sp1.name} ×3)");
        EditorUtility.DisplayDialog("完了",
            $"S2_Feint.anim を作成しました。\n場所: {savePath}\n\n再生順:\n  {sp0.name} × 1コマ\n  {sp1.name} × 3コマ",
            "OK");
    }

    // ---- Throw ステート修正 ----
    [MenuItem("Tools/Samurai2/Throw アニメ修正（S2_Throw をステートに割り当て）")]
    public static void FixThrowState()
    {
        // S2_Throw.anim を読み込む
        string clipPath = $"{OUT_PATH}/S2_Throw.anim";
        var throwClip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
        if (throwClip == null)
        {
            // クリップが未生成なら今すぐ作る
            throwClip = BuildClip("THROW", "S2_Throw", loop: false);
            if (throwClip == null)
            {
                EditorUtility.DisplayDialog("エラー",
                    $"S2_Throw.anim の作成に失敗しました。\nTHROW.png が {SPRITE_BASE} に存在するか確認してください。", "OK");
                return;
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        // コントローラーを開く
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(CTRL_PATH);
        if (ctrl == null)
        {
            EditorUtility.DisplayDialog("エラー", $"コントローラーが見つかりません:\n{CTRL_PATH}", "OK");
            return;
        }

        var sm = ctrl.layers[0].stateMachine;

        // Throw ステートを検索または新規作成
        AnimatorState throwState = null;
        foreach (var cs in sm.states)
            if (cs.state.name == "Throw") { throwState = cs.state; break; }

        if (throwState != null)
        {
            throwState.motion = throwClip;
            Debug.Log($"[Samurai2Special] Throw ステートのモーションを更新: {throwClip.name}");
        }
        else
        {
            // ステートがなければ新規作成
            throwState        = sm.AddState("Throw", new Vector3(880, 490));
            throwState.motion = throwClip;
            throwState.writeDefaultValues = true;

            // AnyState → Throw トランジション
            if (!ctrl.parameters.Any(p => p.name == "Throw"))
                ctrl.AddParameter("Throw", AnimatorControllerParameterType.Trigger);

            var t1 = sm.AddAnyStateTransition(throwState);
            t1.AddCondition(AnimatorConditionMode.If, 0, "Throw");
            t1.duration = 0f; t1.hasExitTime = false; t1.canTransitionToSelf = false;

            // Throw → Idle
            AnimatorState idleState = null;
            foreach (var cs in sm.states)
                if (cs.state.name == "Idle") { idleState = cs.state; break; }
            if (idleState != null)
            {
                var t2 = throwState.AddTransition(idleState);
                t2.hasExitTime = true; t2.exitTime = 0.95f; t2.duration = 0f;
            }
            Debug.Log("[Samurai2Special] Throw ステートを新規作成");
        }

        EditorUtility.SetDirty(ctrl);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        EditorUtility.DisplayDialog("完了",
            $"Throw ステートに {throwClip.name} を割り当てました。\n\n" +
            "次に EnemyAI Inspector の\n「Throw Clip」フィールドにも\n" +
            $"{clipPath}\nをドラッグしてください。", "OK");
    }

    // ---- メインエントリ ----
    [MenuItem("Tools/Samurai2/DASH・DASH ATTACK・THROW セットアップ")]
    public static void SetupAll()
    {
        // 1. スプライトスライス
        foreach (var name in new[] { "DASH", "DASH ATTACK", "DUST EFFECT", "SHURIKEN", "THROW" })
            SliceAndFix($"{SPRITE_BASE}/{name}.png");
        AssetDatabase.Refresh();

        // 2. アニメクリップ作成
        var dashClip      = BuildClip("DASH",        "S2_Dash",       loop: false);
        var dashAtkClip   = BuildClip("DASH ATTACK", "S2_DashAttack", loop: false);
        var dustClip      = BuildClip("DUST EFFECT", "S2_DustEffect", loop: false);
        var throwClip     = BuildClip("THROW",       "S2_Throw",      loop: false);
        var shurikenClip  = BuildClip("SHURIKEN",    "S2_Shuriken",   loop: true);  // 手裏剣は回転ループ
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 3. DustEffect プレハブ作成
        var dustPrefab     = MakeDustEffectPrefab(dustClip);

        // 4. Shuriken プレハブ作成
        var shurikenPrefab = MakeShurikenPrefab(shurikenClip);

        // 5. Samurai2 の AnimatorController に Dash・DashAttack・Throw ステートを追加
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(CTRL_PATH);
        if (ctrl == null)
        {
            Debug.LogError($"[Samurai2Special] Controller が見つかりません: {CTRL_PATH}");
            return;
        }
        AddToController(ctrl, dashClip, dashAtkClip, throwClip);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("✅ Samurai2 DASH・THROW セットアップ完了");
        EditorUtility.DisplayDialog("完了",
            "Samurai2 に DASH / DASH ATTACK / THROW を追加しました。\n\n" +
            $"生成されたプレハブ:\n" +
            $"  {OUT_PATH}/DustEffect.prefab\n" +
            $"  {OUT_PATH}/Shuriken.prefab\n\n" +
            "シーンの Samurai2 敵の EnemyAI Inspector に\n" +
            "Dust Effect Prefab / Shuriken Prefab をドラッグして\n" +
            "Can Dash / Can Dash Attack / Can Throw をオンにしてください。",
            "OK");
    }

    // -------------------------------------------------------
    //  スプライトスライス（タイトスライス＋足元ピボット）
    // -------------------------------------------------------
    static void SliceAndFix(string assetPath)
    {
        var imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (imp == null) { Debug.LogWarning($"[Samurai2Special] 見つかりません: {assetPath}"); return; }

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

        string bn    = System.IO.Path.GetFileNameWithoutExtension(assetPath);
        var rects    = TightSlice(tex, bn);
        if (rects.Length == 0) { Debug.LogWarning($"[Samurai2Special] フレーム未検出: {assetPath}"); return; }

        var factory  = new SpriteDataProviderFactories();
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
        Debug.Log($"[Samurai2Special] スライス: {bn} ({rects.Length}フレーム)");
    }

    static SpriteRect[] TightSlice(Texture2D tex, string baseName)
    {
        var pixels = tex.GetPixels32();
        int w = tex.width, h = tex.height;

        // 空列を検出
        var empty = new bool[w];
        for (int x = 0; x < w; x++)
        {
            bool allAlpha = true;
            for (int y = 0; y < h; y++) if (pixels[y * w + x].a > 10) { allAlpha = false; break; }
            empty[x] = allAlpha;
        }

        // 連続した非空列 = フレーム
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
            Debug.LogError($"[Samurai2Special] スプライトなし: {path}");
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
        Debug.Log($"[Samurai2Special] クリップ: {savePath} ({sprites.Length}フレーム)");
        return AssetDatabase.LoadAssetAtPath<AnimationClip>(savePath);
    }

    // -------------------------------------------------------
    //  DustEffect プレハブ
    //    GameObject: SpriteRenderer + Animator(DustEffectCtrl) + DustEffect.cs
    // -------------------------------------------------------
    static GameObject MakeDustEffectPrefab(AnimationClip dustClip)
    {
        // ── DustEffect 専用 AnimatorController ──
        string ctrlPath = $"{OUT_PATH}/DustEffectCtrl.controller";
        AssetDatabase.DeleteAsset(ctrlPath);
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ctrlPath);
        var sm   = ctrl.layers[0].stateMachine;

        var state = sm.AddState("DustEffect", new Vector3(200, 100));
        if (dustClip != null) state.motion = dustClip;
        state.writeDefaultValues = true;
        sm.defaultState = state;

        EditorUtility.SetDirty(ctrl);
        AssetDatabase.SaveAssets();

        // ── GameObject 作成 ──
        var go = new GameObject("DustEffect");

        // SpriteRenderer：最初のフレームをデフォルトに
        var sr = go.AddComponent<SpriteRenderer>();
        if (dustClip != null)
        {
            var bind = EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite");
            var keys = AnimationUtility.GetObjectReferenceCurve(dustClip, bind);
            if (keys != null && keys.Length > 0) sr.sprite = keys[0].value as Sprite;
        }
        sr.sortingLayerName = "Default";
        sr.sortingOrder     = -1;  // キャラより後ろ

        // Animator
        var anim = go.AddComponent<Animator>();
        anim.runtimeAnimatorController = ctrl;

        // DustEffect スクリプト（自動削除）
        // クリップ長から lifetime を計算（デフォルト 0.6s）
        float clipLen = dustClip != null ? dustClip.length : 0.6f;
        var de = go.AddComponent<DustEffect>();
        var so = new SerializedObject(de);
        var lp = so.FindProperty("lifetime");
        if (lp != null) { lp.floatValue = clipLen + 0.05f; so.ApplyModifiedProperties(); }

        // プレハブ保存
        string prefabPath = $"{OUT_PATH}/DustEffect.prefab";
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
        Object.DestroyImmediate(go);
        Debug.Log($"[Samurai2Special] DustEffect プレハブ: {prefabPath}");
        return prefab;
    }

    // -------------------------------------------------------
    //  Shuriken プレハブ
    //    GameObject: SpriteRenderer + Animator(ShurikenCtrl) + ShurikenProjectile.cs
    // -------------------------------------------------------
    static GameObject MakeShurikenPrefab(AnimationClip spinClip)
    {
        // ── Shuriken 専用 AnimatorController ──
        string ctrlPath = $"{OUT_PATH}/ShurikenCtrl.controller";
        AssetDatabase.DeleteAsset(ctrlPath);
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ctrlPath);
        var sm   = ctrl.layers[0].stateMachine;

        var state = sm.AddState("Spin", new Vector3(200, 100));
        if (spinClip != null) state.motion = spinClip;
        state.writeDefaultValues = true;
        sm.defaultState = state;

        EditorUtility.SetDirty(ctrl);
        AssetDatabase.SaveAssets();

        // ── GameObject 作成 ──
        var go = new GameObject("Shuriken");

        var sr = go.AddComponent<SpriteRenderer>();
        if (spinClip != null)
        {
            var bind = EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite");
            var keys = AnimationUtility.GetObjectReferenceCurve(spinClip, bind);
            if (keys != null && keys.Length > 0) sr.sprite = keys[0].value as Sprite;
        }
        sr.sortingLayerName = "Default";
        sr.sortingOrder     = 5;

        // Animator（スプライトが1枚だけならスキップでも可）
        if (spinClip != null)
        {
            var anim = go.AddComponent<Animator>();
            anim.runtimeAnimatorController = ctrl;
        }

        // ShurikenProjectile
        go.AddComponent<ShurikenProjectile>();

        string prefabPath = $"{OUT_PATH}/Shuriken.prefab";
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
        Object.DestroyImmediate(go);
        Debug.Log($"[Samurai2Special] Shuriken プレハブ: {prefabPath}");
        return prefab;
    }

    // -------------------------------------------------------
    //  PandaController に Dash / DashAttack / Throw ステートを追加
    // -------------------------------------------------------
    static void AddToController(AnimatorController ctrl,
        AnimationClip dashClip, AnimationClip dashAtkClip, AnimationClip throwClip)
    {
        foreach (var w in Resources.FindObjectsOfTypeAll<EditorWindow>())
            if (w.GetType().Name == "AnimatorControllerTool") w.Close();

        var sm = ctrl.layers[0].stateMachine;

        // ---- パラメータ追加 ----
        void AddTrigger(string name)
        {
            if (!ctrl.parameters.Any(p => p.name == name))
                ctrl.AddParameter(name, AnimatorControllerParameterType.Trigger);
        }
        AddTrigger("Dash");
        AddTrigger("DashAttack");
        AddTrigger("Throw");

        // Idle ステートを検索（TrExit 先）
        AnimatorState idleState = null;
        foreach (var cs in sm.states)
            if (cs.state.name == "Idle") { idleState = cs.state; break; }

        // ---- ステート追加ヘルパー ----
        void AddState(string stateName, AnimationClip clip, string triggerName, Vector3 pos)
        {
            // 既存ステートがあればモーションだけ上書きして終了
            var existing = sm.states.FirstOrDefault(s => s.state.name == stateName);
            if (existing.state != null)
            {
                existing.state.motion = clip;
                Debug.Log($"[Samurai2Special] {stateName} モーション上書き → {clip?.name}");
                return;
            }

            // 新規作成
            var s = sm.AddState(stateName, pos);
            s.motion = clip;
            s.writeDefaultValues = true;

            var t1 = sm.AddAnyStateTransition(s);
            t1.AddCondition(AnimatorConditionMode.If, 0, triggerName);
            t1.duration = 0f; t1.hasExitTime = false; t1.canTransitionToSelf = false;

            if (idleState != null)
            {
                var t2 = s.AddTransition(idleState);
                t2.hasExitTime = true; t2.exitTime = 0.95f; t2.duration = 0f;
            }
            Debug.Log($"[Samurai2Special] ステート追加: {stateName}");
        }

        AddState("Dash",       dashClip,    "Dash",       new Vector3(480, 490));
        AddState("DashAttack", dashAtkClip, "DashAttack", new Vector3(680, 490));
        AddState("Throw",      throwClip,   "Throw",      new Vector3(880, 490));

        EditorUtility.SetDirty(ctrl);
    }
}
