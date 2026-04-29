using System.Collections;
using UnityEngine;

public class CameraParryEffect : MonoBehaviour
{
    [Header("ズーム量（小さいほど近い）")]
    [SerializeField] private float zoomInSize   = 3.5f;
    [SerializeField] private float zoomInTime   = 0.06f;

    [Header("自動解除")]
    [SerializeField] private float autoResetDelay   = 3f;
    [SerializeField] private float zoomOutTime      = 0.4f;

    [Header("追従")]
    [SerializeField] private float followOffsetY = 0.5f;

    private Camera cam;
    private float  defaultSize;
    private Coroutine current;
    private Transform followTarget;
    private bool following;
    private CameraFollow cameraFollow;

    void Awake()
    {
        cam          = GetComponent<Camera>();
        defaultSize  = cam.orthographicSize;
        cameraFollow = GetComponent<CameraFollow>();
    }

    public void TriggerZoom(Transform target = null)
    {
        followTarget = target;
        if (current != null) StopCoroutine(current);
        current = StartCoroutine(DoZoom());
    }

    void LateUpdate()
    {
        if (!following || followTarget == null) return;
        // ターゲットが死んだら追従を即座に停止
        if (IsTargetDead()) { following = false; return; }
        Vector3 p = transform.position;
        p.x = followTarget.position.x;
        p.y = followTarget.position.y + followOffsetY;
        transform.position = p;
    }

    bool IsTargetDead()
    {
        if (followTarget == null) return true;
        var enemy = followTarget.GetComponent<EnemyAI>();
        return enemy != null && enemy.IsDead;
    }

    IEnumerator DoZoom()
    {
        // ズーム中は CameraFollow を止めて位置を自分で制御
        if (cameraFollow) cameraFollow.enabled = false;
        following = followTarget != null;

        // ---- ズームイン ----
        float elapsed    = 0f;
        float startSize  = cam.orthographicSize;
        Vector3 startPos = transform.position;
        Vector3 targetPos = followTarget != null
            ? new Vector3(followTarget.position.x, followTarget.position.y + followOffsetY, startPos.z)
            : startPos;

        while (elapsed < zoomInTime)
        {
            elapsed += Time.unscaledDeltaTime;
            float k = elapsed / zoomInTime;
            cam.orthographicSize = Mathf.Lerp(startSize, zoomInSize, k);
            if (followTarget != null)
                transform.position = Vector3.Lerp(startPos, targetPos, k);
            yield return null;
        }
        cam.orthographicSize = zoomInSize;

        // 自動解除待機：ターゲットが死んだ瞬間に中断して即ズームアウトへ
        float delayElapsed = 0f;
        while (delayElapsed < autoResetDelay)
        {
            if (IsTargetDead()) break;
            delayElapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        // ---- ズームアウト ----
        // CameraFollow を先に再開 → 位置は CameraFollow に任せ、サイズだけ戻す
        following = false;
        if (cameraFollow) cameraFollow.enabled = true;

        elapsed   = 0f;
        startSize = cam.orthographicSize;
        while (elapsed < zoomOutTime)
        {
            elapsed += Time.unscaledDeltaTime;
            float k = elapsed / zoomOutTime;
            cam.orthographicSize = Mathf.Lerp(startSize, defaultSize, k);
            // 位置は CameraFollow が自動でプレイヤーに追従するので触らない
            yield return null;
        }
        cam.orthographicSize = defaultSize;
        followTarget = null;
    }
}
