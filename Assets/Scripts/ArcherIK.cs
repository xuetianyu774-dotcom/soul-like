using UnityEngine;

/// <summary>
/// 弓箭手的瞄准姿势（用人形 IK 摆出来，不需要专门的射箭动画）：
///   左手伸直举弓、指向玩家；右手从弓那里（搭箭）拉到下巴旁边（拉满）；头看着玩家。
/// 挂在敌人的模型上（和 Animator 同一个物体），Animator Controller 的层要勾上 IK Pass
/// （Setup Enemy Animation 会自动勾）。数值来自 EnemyArcher（AimWeight、Draw、AimTarget）。
/// </summary>
[RequireComponent(typeof(Animator))]
public class ArcherIK : MonoBehaviour
{
    public EnemyArcher archer;

    Animator animator;
    Transform leftShoulder, rightShoulder, head;

    void Awake()
    {
        animator = GetComponent<Animator>();
        if (archer == null) archer = GetComponentInParent<EnemyArcher>();
    }

    void Start()
    {
        if (!animator.isHuman) return;
        leftShoulder = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        rightShoulder = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
        head = animator.GetBoneTransform(HumanBodyBones.Head);
    }

    void OnAnimatorIK(int layerIndex)
    {
        float w = archer != null ? archer.AimWeight : 0f;
        if (w <= 0.001f || leftShoulder == null || rightShoulder == null || head == null)
        {
            animator.SetLookAtWeight(0f);
            animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, 0f);
            animator.SetIKPositionWeight(AvatarIKGoal.RightHand, 0f);
            animator.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, 0f);
            animator.SetIKHintPositionWeight(AvatarIKHint.RightElbow, 0f);
            return;
        }

        float s = archer.Scale;
        Vector3 target = archer.AimTarget;

        // 头（和一点点上身）看着玩家
        animator.SetLookAtWeight(w, 0.2f, 0.9f, 0f, 0.6f);
        animator.SetLookAtPosition(target);

        // 左手：从肩膀往玩家方向伸直
        Vector3 aim = (target - leftShoulder.position).normalized;
        Vector3 leftHand = leftShoulder.position + aim * archer.LeftArmLength * 0.95f;

        // 右手：搭箭时在弓旁边，拉满时在下巴下面
        Vector3 nock = leftHand - aim * 0.15f * s;
        Vector3 anchor = head.position + Vector3.down * 0.13f * s + aim * 0.04f * s;
        Vector3 rightHand = Vector3.Lerp(nock, anchor, archer.Draw);

        animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, w);
        animator.SetIKPosition(AvatarIKGoal.LeftHand, leftHand);
        animator.SetIKPositionWeight(AvatarIKGoal.RightHand, w);
        animator.SetIKPosition(AvatarIKGoal.RightHand, rightHand);

        // 手肘往哪边弯：左肘稍微往下，右肘往后抬（拉弓的样子）
        animator.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, w * 0.5f);
        animator.SetIKHintPosition(AvatarIKHint.LeftElbow, leftShoulder.position + aim * archer.LeftArmLength * 0.5f + Vector3.down * 0.15f * s);
        animator.SetIKHintPositionWeight(AvatarIKHint.RightElbow, w * 0.7f);
        animator.SetIKHintPosition(AvatarIKHint.RightElbow, rightShoulder.position - aim * 0.35f * s + Vector3.up * 0.05f * s);
    }
}
