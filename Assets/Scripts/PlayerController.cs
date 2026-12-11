using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 第三人称角色控制：移动、冲刺、翻滚。
/// 键鼠：WASD 移动；空格 短按 = 翻滚，长按 = 冲刺。
/// 手柄：左摇杆移动；B / ○ 短按 = 翻滚，长按 = 冲刺（按下左摇杆也能冲刺）。
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class PlayerController : MonoBehaviour
{
    [Header("引用")]
    [Tooltip("用来决定移动方向的相机，留空会自动用 Main Camera")]
    public Transform cameraTransform;
    [Tooltip("角色外观（翻滚时会被压扁，方便看出效果）")]
    public Transform body;

    [Header("移动")]
    public float walkSpeed = 4f;
    public float sprintSpeed = 7f;
    [Tooltip("锁定敌人时的走路速度（侧移会慢一点）")]
    public float lockedWalkSpeed = 3f;
    [Tooltip("转身速度，越大转得越快")]
    public float rotationSpeed = 12f;
    public float gravity = -20f;

    [Header("翻滚")]
    public float rollSpeed = 10f;
    [Tooltip("翻滚持续时间（秒）")]
    public float rollDuration = 0.5f;
    [Tooltip("翻滚结束后多久才能再次翻滚（秒）")]
    public float rollCooldown = 0.2f;
    [Tooltip("空格按住超过这个时间（秒）就算冲刺，松开时不再翻滚")]
    public float rollTapTime = 0.3f;
    [Tooltip("翻滚键提前按能记住多久（秒），比如攻击还没收招时先按")]
    public float rollBufferTime = 0.3f;

    [Header("受击")]
    [Tooltip("被打中后多久不能行动（秒）")]
    public float hitStunDuration = 0.5f;
    [Tooltip("被重击（一下掉很多血，见 PlayerStats 的 Heavy Hit Damage）后多久不能行动（秒）。Setup Player Animation 会按动作长度自动填")]
    public float heavyHitStunDuration = 0.85f;
    [Tooltip("被重击时往后推的速度（米/秒）：最少")]
    public float heavyKnockbackMin = 6f;
    [Tooltip("被重击时往后推的速度（米/秒）：最多")]
    public float heavyKnockbackMax = 9f;

    [Header("摔落")]
    [Tooltip("从多高摔下来开始掉血（米）")]
    public float safeFallHeight = 4f;
    [Tooltip("从多高摔下来直接摔死（米）")]
    public float lethalFallHeight = 15f;
    [Tooltip("掉到这个高度以下直接死亡（掉出地图）")]
    public float killHeight = -30f;

    [Header("体力消耗")]
    public float rollStaminaCost = 20f;
    [Tooltip("冲刺时每秒消耗的体力")]
    public float sprintStaminaPerSecond = 15f;

    /// <summary>是否正在翻滚（翻滚中无敌）</summary>
    public bool IsRolling { get; private set; }

    /// <summary>是否正在冲刺</summary>
    public bool IsSprinting { get; private set; }

    /// <summary>最后一次稳稳站在地上的位置（掉坑摔死时，血迹放在这里，而不是坑底）</summary>
    public Vector3 LastSafePosition { get; set; }

    /// <summary>当前按的移动方向（已换算成相对相机，世界坐标）。没按就是零。</summary>
    public Vector3 MoveInputDirection { get; private set; }

    /// <summary>是否正处于被打中的硬直（被打倒在地上也算）</summary>
    public bool IsStunned => hitStunTimer > 0f;

    [Header("被打倒（盾被破防时）")]
    [Tooltip("往后倒下去要多久（秒）。Setup Player Animation 会按摔倒动作的长度自动设置")]
    public float knockdownFallTime = 1.2f;
    [Tooltip("倒地后躺多久才开始爬（秒）")]
    public float knockdownLieTime = 0.3f;
    [Tooltip("爬起来要多久（秒）。Setup Player Animation 会按起身动作的长度自动设置")]
    public float getUpTime = 1.5f;
    [Tooltip("躺在地上时按翻滚可以直接滚开，不用等慢慢爬起来")]
    public bool rollToRecover = true;
    [Tooltip("倒下多久以后（秒）怪物就能打到你。刚被打倒那一下无敌，之后躺在地上会被追打、被处决。\n" +
             "不会早于摔到地上（Knockdown Fall Time）：那时才能按翻滚滚开，保证每一刀都来得及躲")]
    public float downVulnerableAfter = 0.6f;
    [Tooltip("爬起来的最后这一段（占起身时间的比例）无敌，不会刚站起来又挨打")]
    [Range(0f, 1f)] public float getUpInvulnerableShare = 0.5f;
    [Tooltip("爬起来（或滚开）以后多久内不会再被打倒（秒），防止被连续打倒起不来")]
    public float reKnockdownImmunity = 1.5f;

    /// <summary>被打倒了：倒下 → 躺着 → 爬起来，整段时间不能动</summary>
    public bool IsKnockedDown => knockdownTimer > 0f;
    /// <summary>被打倒后正在爬起来</summary>
    public bool IsGettingUp => IsKnockedDown && knockdownTimer <= getUpTime;
    /// <summary>被打倒后过了多久（秒）</summary>
    public float KnockdownElapsed => IsKnockedDown ? Time.time - knockdownStartedAt : 0f;
    /// <summary>已经倒在地上了（可以翻滚起身）</summary>
    public bool IsOnGround => IsKnockedDown && KnockdownElapsed >= knockdownFallTime;
    /// <summary>倒在地上、会挨打（刚摔下去的那一下和快站起来的那一段不会）</summary>
    public bool IsDownVulnerable => IsKnockedDown && KnockdownElapsed >= Mathf.Max(downVulnerableAfter, knockdownFallTime)
        && knockdownTimer > getUpTime * getUpInvulnerableShare;
    /// <summary>躺在地上、还没开始爬（怪物处决用）</summary>
    public bool IsLyingDown => IsDownVulnerable && !IsGettingUp;
    /// <summary>现在能不能被打倒（刚爬起来的一小段时间不会）</summary>
    public bool CanBeKnockedDown => !IsKnockedDown && Time.time >= knockdownImmuneUntil;
    /// <summary>被打倒的次数（动画脚本用它重播摔倒动作）</summary>
    public int KnockdownCount { get; private set; }
    float KnockdownTotal => knockdownFallTime + knockdownLieTime + getUpTime;

    /// <summary>用盾挡住攻击后，被震得退一小步（不能动，但盾还举着）</summary>
    public bool IsGuardStunned => guardStunTimer > 0f;

    /// <summary>是否正在喝回血瓶</summary>
    public bool IsDrinking => healing != null && healing.IsDrinking;

    /// <summary>被打中的次数，每次被打中加 1（动画脚本用它来重播受击动作）</summary>
    public int HitCount { get; private set; }

    /// <summary>上一次被打中是不是重击（动画脚本用它挑受击动作）</summary>
    public bool LastHitHeavy { get; private set; }

    /// <summary>上一次被打中时被推向哪边（水平、长度 1）：身体往这边晃</summary>
    public Vector3 LastHitDirection { get; private set; }

    /// <summary>
    /// 被篝火等互动接管：不能移动、翻滚、攻击、喝药、举盾，动作由互动脚本播放。
    /// </summary>
    public bool ControlLocked { get; set; }

    /// <summary>正在爬梯子：位置由 Ladder 脚本移动，这里不加重力、不算摔落</summary>
    public bool IsClimbing { get; set; }

    CharacterController controller;
    PlayerStats stats;
    PlayerLockOn lockOn;
    PlayerCombat combat;
    PlayerHealing healing;
    PlayerBlock block;
    float verticalVelocity;
    float hitStunTimer;
    float guardStunTimer;
    float knockdownTimer;
    float knockdownStartedAt;
    float knockdownImmuneUntil;
    Vector3 knockbackVelocity;
    float knockbackDecay = 20f; // 击退速度每秒减多少（重击减得慢，滑得远）
    float rollTimer;
    float cooldownTimer;
    float rollBufferTimer;
    float dodgeHoldTime;
    bool dodgeWasHeld;
    Vector3 rollDirection;
    Vector3 bodyBaseScale;
    Vector3 bodyBasePosition;
    bool squashOnRoll;
    bool wasGrounded = true;
    float fallStartY;

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        LastSafePosition = transform.position;
        stats = GetComponent<PlayerStats>();
        lockOn = GetComponent<PlayerLockOn>();
        combat = GetComponent<PlayerCombat>();
        healing = GetComponent<PlayerHealing>();
        block = GetComponent<PlayerBlock>();
        if (cameraTransform == null && Camera.main != null)
            cameraTransform = Camera.main.transform;
        if (body != null)
        {
            bodyBaseScale = body.localScale;
            bodyBasePosition = body.localPosition;
        }
        // 换成有动画的人物模型后，翻滚就交给动画，不再压扁
        squashOnRoll = body != null && body.GetComponentInChildren<Animator>() == null;
        fallStartY = transform.position.y;
    }

    void OnEnable()
    {
        // 关掉中文输入法：否则按 Shift 会切到中文模式，WASD 被输入法拿去拼字
        if (Keyboard.current != null) Keyboard.current.SetIMEEnabled(false);
    }

    void OnDisable()
    {
        // 退出游戏时恢复，不影响你在编辑器里打中文
        if (Keyboard.current != null) Keyboard.current.SetIMEEnabled(true);
    }

    void Update()
    {
        bool dead = stats != null && stats.IsDead;
        if (dead && IsRolling) EndRoll();

        // 死了、或者在篝火互动中，就不响应输入，只受重力
        Vector3 moveDirection = dead || ControlLocked ? Vector3.zero : CameraRelative(ReadMoveInput());
        MoveInputDirection = moveDirection;
        cooldownTimer -= Time.deltaTime;
        hitStunTimer -= Time.deltaTime;
        guardStunTimer -= Time.deltaTime;
        knockdownTimer -= Time.deltaTime;
        rollBufferTimer -= Time.deltaTime;

        // 空格：短按松开 = 翻滚，按住 = 冲刺
        bool sprintHeld = ReadDodgeButton();

        // 爬梯子：Ladder 脚本负责上下移动，这里不加重力（掉下来的高度从松手的地方开始算）
        if (IsClimbing && !dead)
        {
            IsSprinting = false;
            verticalVelocity = 0f;
            fallStartY = transform.position.y;
            wasGrounded = true;
            return;
        }

        // 攻击中只有收招后半段才能翻滚取消；被打中硬直、喝药时不能翻滚
        bool attackAllowsRoll = combat == null || combat.CanBeCanceled;
        // 倒在地上时按翻滚：直接滚开起身（爬起来的那段时间不用等）
        bool wakeRoll = rollToRecover && IsOnGround;
        if (rollBufferTimer > 0f && !dead && !IsRolling && (!IsStunned || wakeRoll) && !IsGuardStunned && !IsDrinking && attackAllowsRoll
            && cooldownTimer <= 0f && controller.isGrounded && HasStamina())
        {
            rollBufferTimer = 0f;
            if (wakeRoll)
            {
                knockdownTimer = 0f; hitStunTimer = 0f; knockbackVelocity = Vector3.zero;
                knockdownImmuneUntil = Time.time + reKnockdownImmunity;
            }
            StartRoll(moveDirection);
        }

        IsSprinting = false;
        Vector3 horizontal;
        if (IsStunned || IsGuardStunned)
        {
            // 被击退，速度慢慢减到 0
            horizontal = knockbackVelocity;
            knockbackVelocity = Vector3.MoveTowards(knockbackVelocity, Vector3.zero, knockbackDecay * Time.deltaTime);
        }
        else if (IsRolling)
        {
            rollTimer += Time.deltaTime;
            float t = rollTimer / rollDuration;
            // 翻滚开始快、结束慢
            horizontal = rollDirection * rollSpeed * Mathf.Lerp(1f, 0.4f, t);
            if (t >= 1f) EndRoll();
        }
        else if (combat != null && combat.IsAttacking)
        {
            // 攻击中不能自由移动，只有出招时往前踏的那一步；转向由 PlayerCombat 负责
            horizontal = combat.LungeVelocity;
        }
        else
        {
            bool drinking = IsDrinking;
            bool blocking = block != null && block.IsBlocking;
            bool sprinting = !drinking && !dead && sprintHeld && moveDirection.sqrMagnitude > 0.01f && HasStamina();
            if (sprinting && stats != null) stats.UseStamina(sprintStaminaPerSecond * Time.deltaTime);
            IsSprinting = sprinting;

            bool locked = lockOn != null && lockOn.IsLocked;
            float speed = sprinting ? sprintSpeed : (locked ? lockedWalkSpeed : walkSpeed);
            if (blocking) speed = Mathf.Min(speed, block.blockWalkSpeed); // 举盾时走得慢
            if (drinking) speed = healing.drinkWalkSpeed; // 喝药时只能慢慢走
            horizontal = moveDirection * speed;

            // 锁定时一直面朝敌人（左右走就是绕着敌人转圈）；冲刺时例外，面朝跑的方向
            Vector3 faceDirection = moveDirection;
            if (locked && !sprinting)
            {
                faceDirection = lockOn.CurrentTarget.transform.position - transform.position;
                faceDirection.y = 0f;
            }
            if (faceDirection.sqrMagnitude > 0.001f && !ControlLocked)
            {
                Quaternion targetRotation = Quaternion.LookRotation(faceDirection);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, rotationSpeed * Time.deltaTime);
            }
        }

        // 重力
        if (controller.isGrounded && verticalVelocity < 0f) verticalVelocity = -2f;
        verticalVelocity += gravity * Time.deltaTime;

        controller.Move((horizontal + Vector3.up * verticalVelocity) * Time.deltaTime);

        UpdateFalling(dead);
    }

    /// <summary>记录离开地面时的最高点，落地时按高度扣血；掉出地图直接死</summary>
    void UpdateFalling(bool dead)
    {
        float y = transform.position.y;
        bool grounded = controller.isGrounded;

        // 死了就不算摔落（不然复活被传送回篝火时，会把之前的高度差也算进去）
        if (dead)
        {
            fallStartY = y;
            wasGrounded = grounded;
            return;
        }

        if (!grounded)
        {
            // 刚离开地面就从这里开始算；在空中往上走（比如跳）也取最高点
            fallStartY = wasGrounded ? y : Mathf.Max(fallStartY, y);
        }
        else if (!wasGrounded && !dead && stats != null)
        {
            float height = fallStartY - y;
            if (height >= lethalFallHeight)
                stats.Kill();
            else if (height > safeFallHeight)
                stats.TakeTrueDamage(stats.maxHealth * (height - safeFallHeight) / (lethalFallHeight - safeFallHeight));
        }
        wasGrounded = grounded;

        // 脚下真的有地（不是站在边缘、身体一半悬空）才记下来
        if (grounded && Physics.Raycast(transform.position + Vector3.up * 0.3f, Vector3.down, 0.8f, ~0, QueryTriggerInteraction.Ignore))
            LastSafePosition = transform.position;

        if (!dead && stats != null && y < killHeight) stats.Kill();
    }

    /// <summary>
    /// 读取空格 / B 键。按住超过 rollTapTime 返回 true（冲刺）；
    /// 短按后松开时记下一次翻滚（放进缓冲区，能翻的时候马上翻）。
    /// </summary>
    bool ReadDodgeButton()
    {
        if (InputBlocker.Blocked || ControlLocked)
        {
            dodgeHoldTime = 0f;
            dodgeWasHeld = false;
            rollBufferTimer = 0f;
            return false;
        }

        var keyboard = Keyboard.current;
        var gamepad = Gamepad.current;
        bool held = (keyboard != null && keyboard.spaceKey.isPressed)
            || (gamepad != null && gamepad.buttonEast.isPressed);

        if (held)
        {
            dodgeHoldTime += Time.deltaTime;
        }
        else
        {
            if (dodgeWasHeld && dodgeHoldTime < rollTapTime) rollBufferTimer = rollBufferTime;
            dodgeHoldTime = 0f;
        }
        dodgeWasHeld = held;

        bool stickSprint = gamepad != null && gamepad.leftStickButton.isPressed;
        return (held && dodgeHoldTime >= rollTapTime) || stickSprint;
    }

    /// <summary>
    /// 被打中：打断攻击，硬直一小会儿，往 knockback 方向被推开。stunDuration &lt; 0 表示用默认硬直时间。
    /// heavy = 重击：踉跄后退的大动作，硬直更久，被推得更远。
    /// </summary>
    public void ApplyHit(Vector3 knockback, float stunDuration = -1f, bool heavy = false)
    {
        if (combat != null) combat.Cancel();
        if (healing != null) healing.Cancel(); // 喝药被打断
        LastHitHeavy = heavy;
        HitCount++;
        hitStunTimer = stunDuration >= 0f ? stunDuration : heavy ? heavyHitStunDuration : hitStunDuration;
        guardStunTimer = 0f;
        rollBufferTimer = 0f;
        knockback.y = 0f;
        bool hasPush = knockback.sqrMagnitude > 0.0001f;
        LastHitDirection = hasPush ? knockback.normalized : -transform.forward;
        if (heavy && hasPush)
            knockback = knockback.normalized * Mathf.Clamp(knockback.magnitude * 1.3f, heavyKnockbackMin, heavyKnockbackMax);
        knockbackDecay = heavy ? 14f : 20f;
        knockbackVelocity = knockback;
    }

    /// <summary>
    /// 被打倒（盾被破防时）：往后摔倒，躺一会儿再爬起来。整段时间不能动，但也不会再挨打（倒地无敌）。
    /// 倒在地上以后按翻滚可以直接滚开。
    /// </summary>
    public void ApplyKnockdown(Vector3 knockback)
    {
        ApplyHit(knockback, KnockdownTotal, true); // 打断攻击、喝药，整段时间都算硬直；按重击推开
        knockdownTimer = KnockdownTotal;
        knockdownStartedAt = Time.time;
        knockdownImmuneUntil = Time.time + KnockdownTotal + reKnockdownImmunity;
        KnockdownCount++;
    }

    /// <summary>
    /// 怪物要处决躺在地上的主角：让主角再多躺 seconds 秒（不会在刀劈下来之前自己爬起来）。
    /// 已经在爬起来了就不管。按翻滚还是可以滚开。
    /// </summary>
    public void ExtendLying(float seconds)
    {
        if (!IsKnockedDown || IsGettingUp) return;
        float need = getUpTime + seconds;
        if (knockdownTimer >= need) return;
        knockdownImmuneUntil += need - knockdownTimer;
        knockdownTimer = need;
        hitStunTimer = Mathf.Max(hitStunTimer, need);
    }

    /// <summary>用盾挡住了攻击：被震退一小步，盾还举着</summary>
    public void ApplyGuardHit(Vector3 knockback, float stunDuration, bool heavy = false)
    {
        guardStunTimer = stunDuration;
        knockback.y = 0f;
        knockbackDecay = heavy ? 12f : 20f; // 重击：滑得更远
        knockbackVelocity = knockback;
    }

    void StartRoll(Vector3 moveDirection)
    {
        if (combat != null) combat.Cancel();
        IsRolling = true;
        rollTimer = 0f;
        if (stats != null) stats.UseStamina(rollStaminaCost);
        GameFeel.Play(Sfx.Roll, transform.position, 0.7f);
        // 有方向输入就往输入方向滚，没有就往正前方滚
        rollDirection = moveDirection.sqrMagnitude > 0.01f ? moveDirection.normalized : transform.forward;
        transform.rotation = Quaternion.LookRotation(rollDirection);

        if (squashOnRoll)
        {
            body.localScale = new Vector3(bodyBaseScale.x * 1.2f, bodyBaseScale.y * 0.5f, bodyBaseScale.z * 1.2f);
            body.localPosition = new Vector3(bodyBasePosition.x, bodyBasePosition.y * 0.5f, bodyBasePosition.z);
        }
    }

    void EndRoll()
    {
        IsRolling = false;
        cooldownTimer = rollCooldown;
        if (squashOnRoll)
        {
            body.localScale = bodyBaseScale;
            body.localPosition = bodyBasePosition;
        }
    }

    bool HasStamina() => stats == null || stats.HasStamina;

    Vector3 CameraRelative(Vector2 input)
    {
        if (cameraTransform == null) return new Vector3(input.x, 0f, input.y);
        Vector3 forward = cameraTransform.forward;
        Vector3 right = cameraTransform.right;
        forward.y = 0f;
        right.y = 0f;
        forward.Normalize();
        right.Normalize();
        return Vector3.ClampMagnitude(forward * input.y + right * input.x, 1f);
    }

    static Vector2 ReadMoveInput()
    {
        Vector2 input = Vector2.zero;
        if (InputBlocker.Blocked) return input;
        var keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.wKey.isPressed) input.y += 1f;
            if (keyboard.sKey.isPressed) input.y -= 1f;
            if (keyboard.dKey.isPressed) input.x += 1f;
            if (keyboard.aKey.isPressed) input.x -= 1f;
        }
        var gamepad = Gamepad.current;
        if (gamepad != null) input += gamepad.leftStick.ReadValue();
        return Vector2.ClampMagnitude(input, 1f);
    }
}
