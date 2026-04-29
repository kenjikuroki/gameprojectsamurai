using UnityEngine;

public class CameraFollow : MonoBehaviour
{
    [Header("追従対象")]
    [SerializeField] private Transform target;

    [Header("追従設定")]
    [SerializeField] private float smoothSpeed   = 5f;
    [SerializeField] private float offsetX       = 0f;
    [SerializeField] private float offsetY       = 0f;
    [Tooltip("追従対象を画面の下から何割の高さに表示するか。0.25 で下半分のさらに中央")]
    [Range(0f, 1f)]
    [SerializeField] private float targetViewportY = 0.25f;

    [Header("Y追従")]
    [SerializeField] private bool  followY       = true;
    [SerializeField] private float minY          = -100f;
    [SerializeField] private float maxY          =  100f;

    [Header("移動制限（マップ端で止める）")]
    [SerializeField] private bool  clampX        = false;
    [SerializeField] private float minX          = -10f;
    [SerializeField] private float maxX          =  10f;

    private float fixedZ;
    private Camera followCamera;

    void Start()
    {
        fixedZ = transform.position.z;
        followCamera = GetComponent<Camera>();
        if (target == null)
        {
            var pm = FindFirstObjectByType<PlayerMove>();
            if (pm != null) target = pm.transform;
        }
    }

    void LateUpdate()
    {
        if (target == null) return;

        float targetX = target.position.x + offsetX;
        float targetY = followY
            ? Mathf.Clamp(GetCameraYForTargetViewport() + offsetY, minY, maxY)
            : transform.position.y;

        if (clampX) targetX = Mathf.Clamp(targetX, minX, maxX);

        Vector3 desired  = new Vector3(targetX, targetY, fixedZ);
        transform.position = Vector3.Lerp(transform.position, desired, smoothSpeed * Time.deltaTime);
    }

    float GetCameraYForTargetViewport()
    {
        if (followCamera == null) followCamera = GetComponent<Camera>();
        if (followCamera == null || !followCamera.orthographic)
            return target.position.y;

        float viewportOffsetFromCenter = 0.5f - Mathf.Clamp01(targetViewportY);
        float worldOffsetFromCenter = viewportOffsetFromCenter * followCamera.orthographicSize * 2f;
        return target.position.y + worldOffsetFromCenter;
    }
}
