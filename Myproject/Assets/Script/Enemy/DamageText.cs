using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;

public class DamageText : MonoBehaviour
{
    float upSpeed;
    float alphaSpeed;
    float destroyTime;
    TextMeshPro text;
    Color alpha;
    public int damage;

    Transform cam;
    // Start is called before the first frame update
    void Start()
    {
        upSpeed = 2.0f;
        alphaSpeed = 2.0f;
        destroyTime = 1.0f;

        text = GetComponent<TextMeshPro>();
        text.text = damage.ToString();
        alpha = text.color;
        Invoke("DestroyText", destroyTime);

        // 오브젝트 이름 대신 MainCamera 태그로 찾는다. 이름이 바뀌어도 깨지지 않는다.
        cam = Camera.main.transform;
    }

    // Update is called once per frame
    void Update()
    {
        transform.Translate(new Vector3(0, upSpeed * Time.deltaTime, 0));

        alpha.a = Mathf.Lerp(alpha.a, 0, Time.deltaTime * alphaSpeed);
        text.color = alpha;

        transform.rotation = cam.rotation;
    }

    void DestroyText()
    {
        Destroy(gameObject);
    }
}
