using UnityEditor;
using UnityEngine;

/// <summary>
/// MultiEnemyManager の Inspector にモード切替ボタンとタイマー表示を追加する。
/// </summary>
[CustomEditor(typeof(MultiEnemyManager))]
public class MultiEnemyManagerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        if (target == null) return;

        // デフォルトの Inspector を描画
        DrawDefaultInspector();

        var mgr = (MultiEnemyManager)target;
        if (mgr == null) return;

        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("── モード切替 ──────────────", EditorStyles.boldLabel);

        // 現在のモードを色付きで表示
        var mode = mgr.BehaviorMode;
        var prevColor = GUI.color;
        GUI.color = mode == EnemyBehaviorMode.Standby
            ? new Color(0.5f, 0.9f, 1f)   // 水色：スタンバイ
            : new Color(1f,   0.5f, 0.4f); // 赤 ：チェイス
        EditorGUILayout.LabelField($"現在のモード：{mode}",
            new GUIStyle(EditorStyles.boldLabel) { fontSize = 12 });
        GUI.color = prevColor;

        EditorGUILayout.Space(4);
        EditorGUILayout.BeginHorizontal();

        // Standby ボタン
        GUI.enabled = Application.isPlaying && mode != EnemyBehaviorMode.Standby;
        if (GUILayout.Button("⬛ Standby に切替", GUILayout.Height(28)))
            mgr.SetBehaviorMode(EnemyBehaviorMode.Standby);

        // Chase ボタン
        GUI.enabled = Application.isPlaying && mode != EnemyBehaviorMode.Chase;
        if (GUILayout.Button("🔴 Chase に切替", GUILayout.Height(28)))
            mgr.SetBehaviorMode(EnemyBehaviorMode.Chase);

        GUI.enabled = true;
        EditorGUILayout.EndHorizontal();

        // タイマー残り時間（プレイ中のみ）
        if (Application.isPlaying)
        {
            float rem = mgr.ChaseTimerRemaining;
            if (rem > 0f)
            {
                EditorGUILayout.Space(4);
                EditorGUILayout.HelpBox(
                    $"⏱ Chase 切替まで：{rem:F1} 秒",
                    MessageType.Warning);
                // 毎フレーム再描画してカウントダウンを見せる
                Repaint();
            }
            else if (mode == EnemyBehaviorMode.Standby)
            {
                EditorGUILayout.HelpBox("タイマー無効（chaseTimerDuration ≤ 0）", MessageType.None);
            }
        }
        else
        {
            EditorGUILayout.HelpBox("ボタンはプレイ中のみ有効です", MessageType.None);
        }
    }
}
