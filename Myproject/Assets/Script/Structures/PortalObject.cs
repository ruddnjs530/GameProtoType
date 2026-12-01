using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class PortalObject : MonoBehaviour
{
    [SerializeField] private GameObject e;
    private bool isTransitioning = false;

    private void OnTriggerStay(Collider other)
    {
        if (isTransitioning || !other.CompareTag("Player") || !InputManager.Instance.IsInteractHold) return;

        Player traveler = other.GetComponent<Player>();
        if (traveler == null) return;

        isTransitioning = true;
        // HP·돈·인벤토리는 Player·Inventory·GameManager가 씬을 넘어 유지되므로 세이브 파일을 거칠 필요가 없다.
        // 씬 로드 후 보스·드론 생성은 BossScene 단독 실행과 같은 경로를 쓰도록 GameManager에 맡긴다.
        GameManager.Instance.TravelToBossScene(traveler);
    }
}
