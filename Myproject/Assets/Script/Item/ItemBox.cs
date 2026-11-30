using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;

public class ItemBox : MonoBehaviour
{
    private bool isPlayerEnter = false;
    private Player player; // 상자 범위 안의 플레이어. 드론이 따라갈 대상으로 넘긴다.

    [SerializeField] private TextMeshPro itemPriceUI;
    [SerializeField] private GameObject[] items;

    private int itemPrice = 15;
    // Start is called before the first frame update
    void Start()
    {
        itemPriceUI.text = itemPrice.ToString() + " $";
    }

    // Update is called once per frame
    void Update()
    {
        if (isPlayerEnter && InputManager.Instance.IsInteract && GameManager.Instance.money >= itemPrice)
        {
            GameObject item = Instantiate(items[Random.Range(0,items.Length)], transform.position, Quaternion.identity);

            DroneObject drone = item.GetComponent<DroneObject>();
            if (drone != null)
            {
                drone.SetTarget(player.transform);
                SpawnManager.Instance.AddDrone();
            }

            GameManager.Instance.DecreaseMoney(itemPrice);
            Destroy(gameObject);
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
        if (other.CompareTag("Player")) isPlayerEnter = false;
    }

}
