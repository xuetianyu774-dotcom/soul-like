using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 简单的第三人称环绕相机：鼠标 / 右摇杆转视角，碰到墙会自动拉近。
/// Esc 释放鼠标，点击游戏画面重新锁定鼠标。
/// </summary>
public class ThirdPersonCamera : MonoBehaviour
{
    [Tooltip("跟随的目标（玩家）")]
    public Transform target;

    [Header("位置")]
    public float distance = 5f;
    [Tooltip("相机围绕的点离角色脚底的高度")]
    public float pivotHeight = 1.6f;
    [Tooltip("跟随平滑度，越大跟得越紧")]
    public float followSmooth = 15f;

    [Header("灵敏度")]
    public float mouseSensitivity = 0.15f;
    public float gamepadSensitivity = 180f;
    public float minPitch = -30f;
    public float maxPitch = 70f;

    [Header("防穿墙")]
    public float collisionRadius = 0.2f;
    public LayerMask collisionMask = ~0;
    [Tooltip("被墙挡住时相机马上拉近；墙不挡了以后，用多快的速度退回原来的距离")]
    public float distanceRecoverSmooth = 4f;

    [Header("锁定（越肩视角，避免角色挡住敌人）")]
    [Tooltip("锁定时相机额外往下俯视的角度")]
    public float lockLookDownAngle = 15f;
    [Tooltip("锁定时相机往右偏多少米，角色会在画面左边，敌人在中间")]
    public float lockSideOffset = 0.9f;
    [Tooltip("锁定时相机额外抬高多少米")]
    public float lockExtraHeight = 0.4f;
    [Tooltip("锁定时相机额外拉远多少米")]
    public float lockExtraDistance = 1f;
    [Tooltip("锁定时相机转向目标的速度")]
    public float lockRotateSmooth = 10f;
    [Tooltip("进入 / 退出锁定视角的过渡速度")]
    public float lockBlendSpeed = 3f;
    [Tooltip("锁定时离敌人比这个近（米），相机转得越来越慢，防止贴脸时画面乱晃")]
    public float lockCloseDistance = 2.5f;

    [Header("背刺（处决）")]
    [Tooltip("背刺时相机转到角色正后方。0 = 正后方；想从侧面看动作可以填 30 之类（正数 = 往右偏）")]
    public float backstabYawOffset = 0f;
    [Tooltip("背刺时相机往下看的角度")]
    public float backstabPitch = 12f;
    [Tooltip("背刺时相机转过去的速度")]
    public float backstabRotateSmooth = 8f;

    [Header("镜头震动（打击感）")]
    [Tooltip("震得最厉害时相机最多偏多少米")]
    public float shakeMaxOffset = 0.12f;
    [Tooltip("震得最厉害时相机最多歪多少度")]
    public float shakeMaxAngle = 2.5f;
    [Tooltip("震动多快消失（每秒减少多少）")]
    public float shakeDecay = 2.2f;
    [Tooltip("震动的频率（越大抖得越快）")]
    public float shakeFrequency = 28f;
    [Tooltip("重击后的“晃”：画面慢慢摇晃、歪一下（和上面的快速抖动叠在一起）。最多歪多少度")]
    public float swayMaxAngle = 2.2f;
    [Tooltip("晃的频率（每秒几下，慢一点才像被砸得头晕）")]
    public float swayFrequency = 3.5f;
    [Tooltip("晃多快停下（每秒减少多少）")]
    public float swayDecay = 1.1f;
    [Tooltip("被打中那一下镜头被顶开的距离倍数（会弹回来）")]
    public float kickStrength = 1f;

    float trauma; // 0~1，被打得越重越大，慢慢减少

    [Header("过场镜头（Boss 登场）")]
    [Tooltip("切到过场镜头 / 切回来要多久（秒）")]
    public float cinematicBlendTime = 0.9f;
    Vector3 cinematicPosition, cinematicLookAt;
    bool cinematic;
    float cinematicWeight;

    /// <summary>过场镜头：放在 position，看着 lookAt（每帧都可以调用来移动镜头）。会慢慢过渡过去</summary>
    public void SetCinematic(Vector3 position, Vector3 lookAt)
    {
        cinematicPosition = position;
        cinematicLookAt = lookAt;
        cinematic = true;
    }

    /// <summary>结束过场镜头：慢慢回到玩家身后，朝 lookDirection 看</summary>
    /// <summary>马上跳到角色身后（读档传送后用，不要从原来的位置慢慢飞过去）</summary>
    public void SnapBehindTarget()
    {
        if (target == null) return;
        EndCinematic(target.forward);
        cinematicWeight = 0f;
        pivot = target.position + Vector3.up * pivotHeight;
    }

    public void EndCinematic(Vector3 lookDirection)
    {
        cinematic = false;
        lookDirection.y = 0f;
        if (lookDirection.sqrMagnitude > 0.01f)
        {
            yaw = Mathf.Atan2(lookDirection.x, lookDirection.z) * Mathf.Rad2Deg;
            pitch = 12f;
        }
    }
    float shakeSeed;

    /// <summary>震一下（GameFeel 调用）。amount 0~1，叠加但不超过 1</summary>
    public void AddShake(float amount)
    {
        trauma = Mathf.Clamp01(trauma + amount);
    }

    float sway, swayPhase, swaySide = 1f;
    Vector3 kickOffset, kickVelocity;

    /// <summary>慢慢地晃几下（重击后头晕的感觉）。amount 0~1</summary>
    public void AddSway(float amount)
    {
        if (amount <= 0f) return;
        if (sway < 0.05f) { swayPhase = 0f; swaySide = Random.value < 0.5f ? -1f : 1f; }
        sway = Mathf.Clamp01(sway + amount);
    }

    /// <summary>镜头被顶开一下再弹回来。direction = 冲击往哪个方向走（世界坐标），amount = 米</summary>
    public void AddKick(Vector3 direction, float amount)
    {
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f || amount <= 0f) return;
        kickVelocity += direction.normalized * amount * kickStrength * 14f + Vector3.down * amount * kickStrength * 4f;
    }

    float yaw;
    float pitch = 15f;
    PlayerCombat combat;
    Vector3 pivot;
    float lockBlend; // 0 = 普通视角，1 = 锁定视角
    PlayerLockOn lockOn;
    float recenterTimer;
    float currentDistance = -1f;
    readonly RaycastHit[] castHits = new RaycastHit[16];

    void Start()
    {
        shakeSeed = Random.Range(0f, 100f);
        if (target != null)
        {
            yaw = target.eulerAngles.y;
            pivot = target.position + Vector3.up * pivotHeight;
            lockOn = target.GetComponent<PlayerLockOn>();
            combat = target.GetComponent<PlayerCombat>();
            if (lockOn != null) lockOn.RecenterRequested += OnRecenterRequested;
        }
        if (!TitleScreen.Showing) SetCursorLocked(true); // 标题画面要用鼠标点按钮，先不锁
    }

    void OnDestroy()
    {
        if (lockOn != null) lockOn.RecenterRequested -= OnRecenterRequested;
    }

    void OnRecenterRequested()
    {
        recenterTimer = 0.3f;
    }

    void LateUpdate()
    {
        if (target == null) return;
        HandleCursor();

        // 背刺时：不用锁定的越肩偏移，相机回到角色正后方，看得清整个背刺动作
        bool backstab = combat != null && combat.IsInvulnerable;
        bool locked = lockOn != null && lockOn.IsLocked;
        float blendSpeed = backstab ? lockBlendSpeed * 2f : lockBlendSpeed;
        lockBlend = Mathf.MoveTowards(lockBlend, locked && !backstab ? 1f : 0f, blendSpeed * Time.deltaTime);
        float blend = Mathf.SmoothStep(0f, 1f, lockBlend);

        // 锁定时围绕的点移到角色右肩上方（越肩视角）
        Vector3 head = target.position + Vector3.up * pivotHeight;
        Vector3 side = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
        Vector3 desiredPivot = head + Vector3.up * (lockExtraHeight * blend) + side * (lockSideOffset * blend);

        // 右边贴着墙时，不要把相机偏进墙里
        Vector3 headToPivot = desiredPivot - head;
        if (headToPivot.sqrMagnitude > 0.0001f &&
            CastIgnoringCharacters(head, headToPivot.normalized, headToPivot.magnitude, out float sideDistance))
            desiredPivot = head + headToPivot.normalized * Mathf.Max(0f, sideDistance - 0.05f);

        pivot = Vector3.Lerp(pivot, desiredPivot, 1f - Mathf.Exp(-followSmooth * Time.deltaTime));

        if (backstab)
            AimForBackstab();
        else if (locked)
            AimAtLockedTarget(head);
        else
        {
            ApplyLookInput();
            SwingBehindOnLadder();
        }

        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
        Vector3 back = rotation * Vector3.back;

        // 相机和角色之间有障碍物时拉近相机
        // （敌人、玩家的身体不算障碍物，不然敌人从相机前走过时画面会一伸一缩）
        float wantedDistance = distance + lockExtraDistance * blend;
        float allowed = wantedDistance;
        if (CastIgnoringCharacters(pivot, back, wantedDistance, out float hitDistance))
            allowed = Mathf.Max(hitDistance, 0.5f);

        // 被挡住：马上拉近（不穿墙）；不挡了：慢慢退回去（不会一下子弹出去）
        if (currentDistance < 0f || allowed < currentDistance) currentDistance = allowed;
        else currentDistance = Mathf.Lerp(currentDistance, allowed, 1f - Mathf.Exp(-distanceRecoverSmooth * Time.deltaTime));

        transform.SetPositionAndRotation(pivot + back * currentDistance, rotation);

        // 过场镜头：从平常的视角慢慢过渡过去 / 回来
        cinematicWeight = Mathf.MoveTowards(cinematicWeight, cinematic ? 1f : 0f, Time.deltaTime / Mathf.Max(0.01f, cinematicBlendTime));
        if (cinematicWeight > 0f)
        {
            float w = Mathf.SmoothStep(0f, 1f, cinematicWeight);
            Vector3 look = cinematicLookAt - cinematicPosition;
            Quaternion cinematicRotation = look.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(look) : transform.rotation;
            transform.SetPositionAndRotation(Vector3.Lerp(transform.position, cinematicPosition, w),
                Quaternion.Slerp(transform.rotation, cinematicRotation, w));
        }
        ApplyShake();
    }

    /// <summary>震动：用柔和的噪声晃一下位置和角度，力度 = trauma 的平方（轻的几乎看不出，重的很明显）</summary>
    void ApplyShake()
    {
        ApplySwayAndKick();
        if (trauma <= 0f) return;
        float shake = trauma * trauma;
        float t = Time.time * shakeFrequency;
        float Noise(float offset) => Mathf.PerlinNoise(shakeSeed + offset, t) * 2f - 1f;
        transform.position += (transform.right * Noise(0f) + transform.up * Noise(10f)) * shakeMaxOffset * shake;
        transform.rotation *= Quaternion.Euler(Noise(20f) * shakeMaxAngle * shake, Noise(30f) * shakeMaxAngle * shake,
            Noise(40f) * shakeMaxAngle * shake);
        trauma = Mathf.Max(0f, trauma - shakeDecay * Time.deltaTime);
    }

    /// <summary>慢慢的摇晃（左右歪 + 轻微点头）和被顶开再弹回来（弹簧）</summary>
    void ApplySwayAndKick()
    {
        // 弹簧：被顶开后很快拉回原位，稍微过头一点再回来。用真实时间：顿帧时画面停住，镜头照样被顶开（更有冲击感）
        float kdt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        kickVelocity += (-kickOffset * 160f - kickVelocity * 15f) * kdt;
        kickOffset += kickVelocity * kdt;
        float dt = Time.deltaTime;
        if (kickOffset.sqrMagnitude > 0.000001f || kickVelocity.sqrMagnitude > 0.0001f)
            transform.position += kickOffset;

        if (sway <= 0f) return;
        swayPhase += dt * swayFrequency * Mathf.PI * 2f;
        float amount = sway * sway;
        float roll = Mathf.Sin(swayPhase) * swaySide * swayMaxAngle * amount;
        float nod = Mathf.Sin(swayPhase * 0.5f + 1.3f) * swayMaxAngle * 0.45f * amount;
        transform.rotation *= Quaternion.Euler(nod, 0f, roll);
        sway = Mathf.Max(0f, sway - swayDecay * dt);
    }

    void ApplyLookInput()
    {
        Vector2 look = Vector2.zero;
        if (!InputBlocker.Blocked)
        {
            if (Cursor.lockState == CursorLockMode.Locked && Mouse.current != null)
                look += Mouse.current.delta.ReadValue() * mouseSensitivity;
            if (Gamepad.current != null)
                look += Gamepad.current.rightStick.ReadValue() * gamepadSensitivity * Time.deltaTime;
        }

        look *= GameSettings.CameraSpeed; // 暂停菜单里的“视角灵敏度”
        if (GameSettings.InvertY) look.y = -look.y;
        yaw += look.x;
        pitch = Mathf.Clamp(pitch - look.y, minPitch, maxPitch);

        // 没目标时按锁定键：相机快速转回角色身后
        if (recenterTimer > 0f)
        {
            recenterTimer -= Time.deltaTime;
            float k = 1f - Mathf.Exp(-15f * Time.deltaTime);
            yaw = Mathf.LerpAngle(yaw, target.eulerAngles.y, k);
            pitch = Mathf.LerpAngle(pitch, 15f, k);
        }
    }

    bool wasOnLadder;
    float ladderSwingTimer;

    /// <summary>
    /// 刚上梯子时：相机转到角色身后（对着墙）。不然从平台上往下爬时，相机还留在平台那一边，
    /// 被平台边缘挡住，一下子拉到角色脸前。转的时候照样可以用鼠标 / 右摇杆看。
    /// </summary>
    void SwingBehindOnLadder()
    {
        bool onLadder = Ladder.Active != null;
        if (onLadder && !wasOnLadder) ladderSwingTimer = 1.2f;
        wasOnLadder = onLadder;
        if (!onLadder || ladderSwingTimer <= 0f) return;
        ladderSwingTimer -= Time.deltaTime;
        float k = 1f - Mathf.Exp(-5f * Time.deltaTime);
        yaw = Mathf.LerpAngle(yaw, target.eulerAngles.y, k);
        pitch = Mathf.LerpAngle(pitch, 12f, k);
    }

    /// <summary>背刺时相机慢慢转到角色正后方（角色背刺时面朝敌人后背，所以敌人也在画面中间）</summary>
    void AimForBackstab()
    {
        float k = 1f - Mathf.Exp(-backstabRotateSmooth * Time.deltaTime);
        yaw = Mathf.LerpAngle(yaw, target.eulerAngles.y + backstabYawOffset, k);
        pitch = Mathf.LerpAngle(pitch, backstabPitch, k);
    }

    /// <summary>
    /// 锁定时让相机对着敌人。方向从角色头顶（不是偏到右肩的那个点）算：
    /// 右肩的点本身是跟着相机角度走的，用它算方向会“相机转 → 点移动 → 方向变 → 相机再转”，贴近敌人时就会来回晃。
    /// 离敌人越近转得越慢，上下角度也慢慢回到平视。
    /// </summary>
    void AimAtLockedTarget(Vector3 head)
    {
        Vector3 toTarget = lockOn.CurrentTarget.LockPoint - head;
        Vector3 flat = new Vector3(toTarget.x, 0f, toTarget.z);
        float flatDistance = flat.magnitude;
        if (flatDistance < 0.6f) return; // 几乎重叠，方向没有意义，先不转

        // 0 = 贴脸，1 = 离得够远
        float far = Mathf.InverseLerp(0.8f, Mathf.Max(0.9f, lockCloseDistance), flatDistance);

        float targetYaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
        float aimPitch = -Mathf.Atan2(toTarget.y, flatDistance) * Mathf.Rad2Deg + lockLookDownAngle;
        float targetPitch = Mathf.Clamp(Mathf.Lerp(15f + lockLookDownAngle, aimPitch, far), minPitch, maxPitch);

        float k = 1f - Mathf.Exp(-lockRotateSmooth * Mathf.Lerp(0.2f, 1f, far) * Time.deltaTime);
        yaw = Mathf.LerpAngle(yaw, targetYaw, k);
        pitch = Mathf.LerpAngle(pitch, targetPitch, k);
    }

    /// <summary>
    /// 往一个方向扫一个小球，找最近的障碍物（墙、地面）。
    /// 角色（带 CharacterController 的玩家和敌人）不算障碍物。
    /// </summary>
    bool CastIgnoringCharacters(Vector3 origin, Vector3 direction, float maxDistance, out float hitDistance)
    {
        hitDistance = maxDistance;
        bool found = false;
        int count = Physics.SphereCastNonAlloc(origin, collisionRadius, direction, castHits, maxDistance, collisionMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            var hit = castHits[i];
            if (hit.collider is CharacterController) continue;
            if (hit.distance <= 0f && hit.point == Vector3.zero) continue; // 一开始就在里面的物体（比如自己）不算
            if (hit.distance < hitDistance)
            {
                hitDistance = hit.distance;
                found = true;
            }
        }
        return found;
    }

    void HandleCursor()
    {
        if (PauseMenu.Active) return; // 有暂停菜单时，鼠标由菜单管（打开时显示，关掉时锁定）
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            SetCursorLocked(false);
        else if (Cursor.lockState != CursorLockMode.Locked && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
            SetCursorLocked(true);
    }

    static void SetCursorLocked(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }
}
