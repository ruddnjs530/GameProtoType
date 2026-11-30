using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class FlyingEnemy : Enemy
{
    [Header("Flying Enemy Settings")]
    [SerializeField] private int rewardMoney = 15; // 처치 시 보상금
    [SerializeField] private float bulletSpeed = 10f; // 총알 속도

    [Header("References")]
    [SerializeField] private Transform shotPos; // 발사 위치
    [SerializeField] private GameObject bulletPrefab; // 총알 프리팹

    // 몸 방향(추적 중 플레이어 쪽, 대상이 없으면 이동 방향)은 Enemy.UpdateBodyFacing이 처리한다.
    // 예전의 "처음 방향으로 복귀" 로직은 쿼터니언 y 성분을 각도처럼 비교했고, 이동 방향과 무관한 쪽을 보게 했다.

    protected override void Attack()
    {
        base.Attack();

        if (!agentTarget) return;

        LookAt(agentTarget);

        if (attackTimer > attackRate)
        {
            attackTimer = 0f;
            //animatorStateInfo = anim.GetCurrentAnimatorStateInfo(0);
            //if (animatorStateInfo.IsName("Attack01") || animatorStateInfo.normalizedTime > 0.95f)
            //{
            //    Quaternion bulletRotation = Quaternion.Euler(0f, 0f, -45f);
            //    GameObject currentBullet = Instantiate(bulletPrefab, shotPos.position, bulletRotation);
            //    Rigidbody rb = currentBullet.GetComponent<Rigidbody>();
            //    rb.AddForce(shotPos.forward * bulletSpeed, ForceMode.Impulse);
            //    attackTimer = 0f;
            //}
        }
        attackTimer += Time.deltaTime;
    }

    private void Shoot() // animation event
    {
        // 애니메이션 이벤트라 대상을 놓친 뒤에도 불릴 수 있다. 대상이 없으면 쏘지 않는다.
        if (agentTarget == null) return;
        Quaternion bulletRotation = Quaternion.Euler(0f, 0f, -45f); // 탄환 회전값 매직넘버 (-45도) 유지 (추후 수정 필요시 변수화)
        GameObject currentBullet = Instantiate(bulletPrefab, shotPos.position, bulletRotation);
        Rigidbody rb = currentBullet.GetComponent<Rigidbody>();
        rb.AddForce(shotPos.forward * bulletSpeed, ForceMode.Impulse);
    }

    protected override void Die()
    {
        GameManager.Instance.IncreaseMoney(rewardMoney);
        base.Die();
    }
}
