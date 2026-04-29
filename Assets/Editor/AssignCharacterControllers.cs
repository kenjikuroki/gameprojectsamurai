using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using System.Collections.Generic;
using System.IO;

/// <summary>
/// Tools/Assign Character Controllers
/// 全シーンの敵 Animator に正しい overrideController を自動割り当て。
/// </summary>
public class AssignCharacterControllers
{
    // 敵名に含まれるキーワード → overrideController パス
    static readonly (string keyword, string ctrlPath)[] CtrlMap =
    {
        ("Panda",        "Assets/Animations/SamuraiPanda/PandaController.controller"),
        ("Samurai2",     "Assets/Animations/Samurai2/Samurai2Ctrl.overrideController"),
        ("Samurai3",     "Assets/Animations/Samurai3/Samurai3Ctrl.overrideController"),
        ("Samurai5",     "Assets/Animations/Samurai5/Samurai5Ctrl.overrideController"),
        ("Samurai6",     "Assets/Animations/Samurai6/Samurai6Ctrl.overrideController"),
        ("Archer",       "Assets/Animations/SamuraiArcher/SamuraiArcherCtrl.overrideController"),
        ("Demon",        "Assets/Animations/SamuraiDemon/SamuraiDemonCtrl.overrideController"),
        ("Wolf",         "Assets/Animations/SamuraiWolf/SamuraiWolfCtrl.overrideController"),
    };

    [MenuItem("Tools/Assign Character Controllers (All Scenes)")]
    public static void AssignAll()
    {
        // 全シーンを処理
        var scenePaths = new List<string>();
        foreach (var guid in AssetDatabase.FindAssets("t:Scene", new[] { "Assets/Scenes" }))
            scenePaths.Add(AssetDatabase.GUIDToAssetPath(guid));

        int total = 0;
        foreach (var scenePath in scenePaths)
        {
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            int n = AssignInScene();
            total += n;
            if (n > 0)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                Debug.Log($"[{Path.GetFileName(scenePath)}] {n}件割り当て & 保存");
            }
        }

        EditorUtility.DisplayDialog("完了",
            $"全シーン処理完了。計 {total} 件の敵に Controller を割り当てました。", "OK");
    }

    static int AssignInScene()
    {
        int count = 0;
        var scene = EditorSceneManager.GetActiveScene();

        // シーン内の全 GameObject を再帰走査（非アクティブも含む）
        foreach (var root in scene.GetRootGameObjects())
        {
            // 自身 + 全子孫の Animator を取得
            foreach (var anim in root.GetComponentsInChildren<Animator>(includeInactive: true))
            {
                string objName = anim.gameObject.name;
                var ctrl = FindController(objName);
                if (ctrl == null) continue;

                if (anim.runtimeAnimatorController == ctrl) continue;

                Undo.RecordObject(anim, "Assign Controller");
                anim.runtimeAnimatorController = ctrl;
                EditorUtility.SetDirty(anim);
                count++;
                Debug.Log($"  {objName} → {ctrl.name}");
            }
        }
        return count;
    }

    static RuntimeAnimatorController FindController(string objName)
    {
        foreach (var (keyword, path) in CtrlMap)
        {
            if (objName.IndexOf(keyword, System.StringComparison.OrdinalIgnoreCase) >= 0)
                return AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(path);
        }
        return null;
    }
}
