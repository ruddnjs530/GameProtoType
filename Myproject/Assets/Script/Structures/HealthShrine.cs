using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class HealthShrine : MonoBehaviour
{
    [SerializeField] TextMesh text;
    [SerializeField] GameObject range;
    bool isPlayerEnter = false;
    Player player; // 범위 안의 플레이어. 이 플레이어의 돈으로 구매한다
    // 회복 효과가 켜져 있는 동안 재구매를 막는다.
    // 막지 않으면 돈이 중복으로 빠지고, 먼저 시작된 끄기 코루틴이 새 효과를 일찍 끈다.
    bool isActive = false;
    int shrinePrice = 10;

    // Start is called before the first frame update
    void Start()
    {
        text.text = shrinePrice.ToString() + " $";
    }

    // Update is called once per frame
    void Update()
    {
        if (!isActive && isPlayerEnter && player != null && InputManager.Instance.IsInteract && player.TrySpendMoney(shrinePrice))
        {
            isActive = true;
            range.SetActive(true);
            text.gameObject.SetActive(false);

            StartCoroutine(healthRangeOff(10.0f));
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            isPlayerEnter = true;
            player = other.GetComponent<Player>();
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.gameObject.tag == "Player") isPlayerEnter = false;
    }

    IEnumerator healthRangeOff(float time)
    {
        yield return new WaitForSeconds(time);
        range.SetActive(false);
        text.gameObject.SetActive(true);
        isActive = false;
    }
}
