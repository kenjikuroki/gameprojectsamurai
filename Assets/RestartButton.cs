using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public class RestartButton : MonoBehaviour
{
    [SerializeField] private int fontSize = 20;

    void OnGUI()
    {
        var style = new GUIStyle(GUI.skin.button) { fontSize = fontSize };
        if (GUI.Button(new Rect(10, 10, 160, 40), "リスタート (R)", style))
            Restart();
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb != null && kb.rKey.wasPressedThisFrame) Restart();

        var gp = Gamepad.current;
        if (gp != null && gp.startButton.wasPressedThisFrame) Restart();
    }

    void Restart()
    {
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }
}
