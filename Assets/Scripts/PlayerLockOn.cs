using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 锁定敌人。
/// 键鼠：Q 或 鼠标中键 锁定 / 解除；锁定时快速左右甩鼠标切换目标。
/// 手柄：按下右摇杆 锁定 / 解除；锁定时右摇杆左右拨切换目标。
/// 附近没有可锁定的目标时，按锁定键会把相机转回角色身后。
/// </summary>
public class PlayerLockOn : MonoBehaviour
{
    [Header("范围")]
    [Tooltip("多远以内的目标可以被锁定")]
    public float lockRange = 20f;
    [Tooltip("目标走出这个距离就自动解除锁定")]
    public float breakRange = 25f;
    [Tooltip("视线检测的起点高度（角色眼睛）")]
    public float eyeHeight = 1.6f;
    [Tooltip("哪些层会挡住视线")]
    public LayerMask obstacleMask = ~0;

    [Header("切换目标")]
    [Tooltip("鼠标甩多快才算切换（越小越灵敏）")]
    public float mouseSwitchThreshold = 80f;
    [Tooltip("两次切换之间的最短间隔（秒）")]
    public float switchCooldown = 0.3f;

    public LockOnTarget CurrentTarget { get; private set; }
    public bool IsLocked => CurrentTarget != null;

    /// <summary>按了锁定键但没有目标时触发，相机会转回角色身后</summary>
    public event Action RecenterRequested;

    Camera cam;
    PlayerStats stats;
    float mouseSwitchAccumulated;
    float nextSwitchTime;
    bool stickWasCentered = true;

    void Awake()
    {
        stats = GetComponent<PlayerStats>();
    }

    void Update()
    {
        if (cam == null) cam = Camera.main;
        if (cam == null) return;

        if (stats != null && stats.IsDead)
        {
            CurrentTarget = null;
            return;
        }

        if (LockPressed())
        {
            if (IsLocked)
            {
                CurrentTarget = null;
            }
            else
            {
                CurrentTarget = FindBestTarget();
                if (CurrentTarget == null) RecenterRequested?.Invoke();
            }
        }

        if (IsLocked && !IsStillValid(CurrentTarget)) CurrentTarget = null;
        if (IsLocked) HandleSwitching();
    }

    // ---------- 选目标 ----------

    /// <summary>挑一个最靠近屏幕中心、离得不太远、没被墙挡住的目标</summary>
    LockOnTarget FindBestTarget()
    {
        LockOnTarget best = null;
        float bestScore = float.MaxValue;
        foreach (var candidate in LockOnTarget.All)
        {
            if (!CanLock(candidate, out Vector3 viewport, out float distance)) continue;
            float offCenter = new Vector2(viewport.x - 0.5f, viewport.y - 0.5f).magnitude;
            float score = offCenter + distance / lockRange * 0.3f;
            if (score < bestScore)
            {
                bestScore = score;
                best = candidate;
            }
        }
        return best;
    }

    /// <summary>在屏幕上当前目标的左边（direction = -1）或右边（+1）找最近的一个</summary>
    LockOnTarget FindTargetToSide(int direction)
    {
        float currentX = cam.WorldToViewportPoint(CurrentTarget.LockPoint).x;
        LockOnTarget best = null;
        float bestGap = float.MaxValue;
        foreach (var candidate in LockOnTarget.All)
        {
            if (candidate == CurrentTarget) continue;
            if (!CanLock(candidate, out Vector3 viewport, out _)) continue;
            float gap = (viewport.x - currentX) * direction;
            if (gap <= 0f) continue; // 在反方向
            if (gap < bestGap)
            {
                bestGap = gap;
                best = candidate;
            }
        }
        return best;
    }

    bool CanLock(LockOnTarget candidate, out Vector3 viewport, out float distance)
    {
        viewport = Vector3.zero;
        distance = 0f;
        if (candidate == null || !candidate.isActiveAndEnabled) return false;

        distance = Vector3.Distance(transform.position, candidate.transform.position);
        if (distance > lockRange) return false;

        // 必须在屏幕里
        viewport = cam.WorldToViewportPoint(candidate.LockPoint);
        if (viewport.z <= 0f || viewport.x < 0f || viewport.x > 1f || viewport.y < 0f || viewport.y > 1f) return false;

        return HasLineOfSight(candidate);
    }

    bool HasLineOfSight(LockOnTarget candidate)
    {
        Vector3 eye = transform.position + Vector3.up * eyeHeight;
        Vector3 toTarget = candidate.LockPoint - eye;
        if (Physics.Raycast(eye, toTarget.normalized, out RaycastHit hit, toTarget.magnitude, obstacleMask, QueryTriggerInteraction.Ignore))
            return hit.transform == candidate.transform || hit.transform.IsChildOf(candidate.transform);
        return true;
    }

    bool IsStillValid(LockOnTarget target)
    {
        return target != null
            && target.isActiveAndEnabled
            && Vector3.Distance(transform.position, target.transform.position) <= breakRange;
    }

    // ---------- 切换目标 ----------

    void HandleSwitching()
    {
        if (InputBlocker.Blocked) return;
        int direction = 0;

        // 鼠标：短时间内累计横向移动超过阈值就算一次“甩”
        if (Mouse.current != null && Cursor.lockState == CursorLockMode.Locked)
        {
            mouseSwitchAccumulated += Mouse.current.delta.ReadValue().x;
            mouseSwitchAccumulated *= Mathf.Exp(-8f * Time.deltaTime); // 慢慢移动不会累积起来
            if (Mathf.Abs(mouseSwitchAccumulated) > mouseSwitchThreshold)
            {
                direction = mouseSwitchAccumulated > 0f ? 1 : -1;
                mouseSwitchAccumulated = 0f;
            }
        }

        // 手柄：右摇杆从中间拨到一边算一次
        if (Gamepad.current != null)
        {
            float x = Gamepad.current.rightStick.ReadValue().x;
            if (stickWasCentered && Mathf.Abs(x) > 0.7f)
            {
                direction = x > 0f ? 1 : -1;
                stickWasCentered = false;
            }
            else if (Mathf.Abs(x) < 0.3f)
            {
                stickWasCentered = true;
            }
        }

        if (direction != 0 && Time.time >= nextSwitchTime)
        {
            var next = FindTargetToSide(direction);
            if (next != null)
            {
                CurrentTarget = next;
                nextSwitchTime = Time.time + switchCooldown;
            }
        }
    }

    static bool LockPressed()
    {
        if (InputBlocker.Blocked) return false;
        var keyboard = Keyboard.current;
        var mouse = Mouse.current;
        var gamepad = Gamepad.current;
        return (keyboard != null && keyboard.qKey.wasPressedThisFrame)
            || (mouse != null && mouse.middleButton.wasPressedThisFrame)
            || (gamepad != null && gamepad.rightStickButton.wasPressedThisFrame);
    }
}
