using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 挂在任何“可以被锁定”的物体上（敌人、Boss）。
/// 所有启用中的目标会登记在 All 列表里，锁定系统从这里挑。
/// </summary>
public class LockOnTarget : MonoBehaviour
{
    public static readonly List<LockOnTarget> All = new List<LockOnTarget>();

    [Tooltip("锁定点相对物体中心的偏移（一般对准胸口）")]
    public Vector3 lockPointOffset = new Vector3(0f, 0.3f, 0f);

    public Vector3 LockPoint => transform.position + lockPointOffset;

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);
}
