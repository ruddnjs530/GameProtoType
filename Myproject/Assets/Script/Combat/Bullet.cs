using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class Bullet : MonoBehaviour
{
    public static event System.Action<Vector3> OnBulletHit;
   private  float destroyTime = 5f;
    private float timer;

    /// <summary>쏜 플레이어. 적이 맞았을 때 반격 대상을 정한다. 터렛·드론 탄환은 null.</summary>
    public Player Owner { get; set; }

    // Update is called once per frame
    private void Update()
    {
        timer += Time.deltaTime;
        if (timer >= destroyTime) Destroy(this.gameObject);
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (collision.gameObject.tag == "Enemy")
        {
            ContactPoint cp = collision.contacts[0];
            Vector3 bulletDirection = GetComponent<Rigidbody>().velocity.normalized;
            collision.gameObject.GetComponent<Enemy>().TakeDamage(GameManager.Instance.bulletDamage, Owner);
            collision.gameObject.GetComponent<Enemy>().LookAtDirection(-bulletDirection);

            OnBulletHit?.Invoke(cp.point);
        }

        if (collision.gameObject.tag == "BossEnemy")
        {
            ContactPoint cp = collision.contacts[0];
            collision.gameObject.GetComponent<BossEnemy>().TakeDamage(GameManager.Instance.bulletDamage);

            OnBulletHit?.Invoke(cp.point);
        }



        Destroy(this.gameObject);
    }
}
