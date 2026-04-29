using UnityEngine;

public class EnemyTypeTestUI : MonoBehaviour
{
    private EnemyAI ai;

    private static readonly string[] Labels = { "ParrySpammer", "Attacker", "Feinter", "Rusher", "Careful", "Dodger" };
    private static readonly Color[] Colors =
    {
        new Color(0.3f, 0.6f, 1.0f), // ParrySpammer 青
        new Color(1.0f, 0.3f, 0.3f), // Attacker 赤
        new Color(0.8f, 0.3f, 1.0f), // Feinter 紫
        new Color(1.0f, 0.6f, 0.1f), // Rusher オレンジ
        new Color(0.3f, 0.8f, 0.4f), // Careful 緑
        new Color(0.2f, 0.9f, 0.9f), // Dodger シアン
    };

    public void Setup(EnemyAI enemyAI)
    {
        ai = enemyAI;
    }

    void OnGUI()
    {
        if (ai == null) return;

        int current = (int)ai.CurrentType;
        float panelW = 480f;
        float panelH = 72f;
        float x = (Screen.width - panelW) * 0.5f;

        // 背景
        GUI.color = new Color(0f, 0f, 0f, 0.65f);
        GUI.DrawTexture(new Rect(x, 4, panelW, panelH), Texture2D.whiteTexture);
        GUI.color = Color.white;

        // 現在タイプラベル
        var labelStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize  = 13,
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
        };
        labelStyle.normal.textColor = Colors[current];
        GUI.Label(new Rect(x, 6, panelW, 22), $"Enemy Type : {Labels[current]}", labelStyle);

        // ボタン横並び
        float btnW = panelW / Labels.Length - 4f;
        var btnStyle = new GUIStyle(GUI.skin.button) { fontSize = 11 };
        for (int i = 0; i < Labels.Length; i++)
        {
            bool isActive = i == current;
            GUI.color = isActive ? Colors[i] : Colors[i] * 0.5f;
            if (GUI.Button(new Rect(x + i * (btnW + 4f), 30, btnW, 40), Labels[i], btnStyle))
                OnTypeSelected((EnemyType)i);
        }
        GUI.color = Color.white;
    }

    void OnTypeSelected(EnemyType type)
    {
        ai?.SetEnemyType(type);
    }
}
