using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class Bullet : MonoBehaviour
{
    // 맞은 위치와 실제로 준 데미지. 데미지 텍스트가 전역 값 대신 이 탄환의 데미지를 표시한다.
    public static event System.Action<Vector3, int> OnBulletHit;
   private  float destroyTime = 5f;
    private float timer;

    /// <summary>쏜 플레이어. 적이 맞았을 때 반격 대상을 정한다. 터렛·드론 탄환은 null.</summary>
    public Player Owner { get; set; }

    /// <summary>이 탄환의 데미지. 쏘는 쪽(Weapon·터렛)이 생성 직후 정한다. 플레이어마다 데미지 버프가 다를 수 있어 전역 값을 읽지 않는다.</summary>
    public int Damage { get; set; } = 10;

    // Update is called once per frame
    private void Update()
    {
        timer += Time.deltaTime;
        if (timer >= destroyTime) Destroy(this.gameObject);
    }

    private void OnCollisionEnter(Collision collision)
    {
        // 태그로 적 종류를 나누지 않고 공통 경로(IDamageable)로 처리한다. 콜라이더가 자식에 있어도 부모의 대상을 찾는다.
        IDamageable target = collision.collider.GetComponentInParent<IDamageable>();
        if (target != null && !target.IsDead)
        {
            ContactPoint cp = collision.contacts[0];
            Vector3 bulletDirection = GetComponent<Rigidbody>().velocity.normalized;
            target.TakeDamage(new DamageInfo(Damage, Owner, cp.point, bulletDirection));

            OnBulletHit?.Invoke(cp.point, Damage);
        }

        Destroy(this.gameObject);
    }
}
