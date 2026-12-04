using UnityEngine;

/// <summary>
/// 测试用：让假人左右来回走，用来检查锁定时相机能不能跟住移动的目标。
/// </summary>
public class DummyMover : MonoBehaviour
{
    [Tooltip("左右移动的幅度（米）")]
    public float amplitude = 3f;
    [Tooltip("移动速度")]
    public float speed = 1f;

    Vector3 startPosition;

    void Start()
    {
        startPosition = transform.position;
    }

    void Update()
    {
        transform.position = startPosition + transform.right * Mathf.Sin(Time.time * speed) * amplitude;
    }
}
