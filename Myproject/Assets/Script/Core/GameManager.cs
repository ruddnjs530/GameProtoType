using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class GameManager : MonoBehaviour
{
    private static GameManager instance = null;

    // 씬 이름을 여러 스크립트에 흩어 두면 이름을 바꿀 때 한 곳을 놓치기 쉬워 여기 모아 둔다.
    public const string FieldSceneName = "SampleScene";
    public const string BossSceneName = "BossScene";

    [Header("Game Settings")]
    public bool canPlayerMove = true; // 플레이어 이동 가능 여부
    public bool isOpenInventory = false; // 인벤토리 열림 상태
    public bool isMenuOpen = false; // 메뉴 열림 상태
    public bool isPlayerAlive = true; // 플레이어 생존 여부

    [Header("Player Stats")]
    public int money = 0; // 보유 자금
    public int bulletDamage = 10; // 총알 데미지

    [Header("Effects")]
    [SerializeField] private ParticleSystem hitParticle; // 피격 효과

    [SerializeField] private float gameOverDelay = 3.0f; // 사망 애니메이션을 보여 준 뒤 게임오버 씬으로 넘어가는 시간
    [SerializeField] private float clearDelay = 3.0f; // 보스 사망 연출을 보여 준 뒤 클리어 씬으로 넘어가는 시간

    // 게임오버·클리어 씬 전환을 한 번만 요청하기 위한 가드. 사망 이벤트가 여러 번 와도 씬은 한 번만 로드한다.
    private bool isRunEnding = false;

    // 보스 씬으로 이동 중인 플레이어. 포탈은 씬과 함께 파괴되므로 씬 로드 후 처리는 유지되는 GameManager가 맡는다.
    private Player bossSceneTraveler;

    // 한 판(런) 동안 씬을 넘어 유지되는 오브젝트 목록.
    // 재시작할 때 이 목록만 정리하면 되도록 DDOL 지정을 이곳 한 곳에서 관리한다.
    private static readonly List<GameObject> runObjects = new List<GameObject>();

    // 플레이어·인벤토리는 스스로 등록한다. 이름·타입으로 씬을 뒤지면 이름이 바뀌거나 인스턴스가 여러 개일 때
    // (BossScene 단독 실행, 멀티플레이) 엉뚱한 대상을 잡거나 실패한다.
    public Player Player { get; private set; }
    public Inventory Inventory { get; private set; }

    public void RegisterPlayer(Player player) { Player = player; }
    public void UnregisterPlayer(Player player) { if (Player == player) Player = null; }
    public void RegisterInventory(Inventory inventory) { Inventory = inventory; }
    public void UnregisterInventory(Inventory inventory) { if (Inventory == inventory) Inventory = null; }

    private void Awake()
    {
        if (instance == null)
        {
            instance = this;
            KeepForRun(gameObject);
        }
        else if (instance != this) // 인스턴스 중복 확인 로직 강화
            Destroy(this.gameObject);
    }

    private void OnDestroy()
    {
        if (instance != this) return;

        // 재시작 후 새 GameManager가 생기므로, 파괴된 인스턴스가 정적 이벤트를 계속 받지 않게 해제한다.
        BossEnemy.OnBossDeath -= BossDeath;
        Player.OnPlayerDeath -= PlayerDeath;
        SceneManager.sceneLoaded -= OnBossSceneLoaded;
    }

    /// <summary>
    /// 씬이 바뀌어도 이번 판이 끝날 때까지 유지할 오브젝트를 등록한다.
    /// DDOL은 루트 오브젝트에만 적용되므로 루트를 등록한다.
    /// </summary>
    public static void KeepForRun(GameObject go)
    {
        GameObject root = go.transform.root.gameObject;
        if (runObjects.Contains(root)) return;

        DontDestroyOnLoad(root);
        runObjects.Add(root);
    }

    /// <summary>
    /// 이번 판에서 유지하던 오브젝트를 모두 파괴한다. 게임오버·클리어 씬은 HUD·플레이어 없이 독립적으로 동작하고,
    /// 타이틀에서 다시 시작하면 SampleScene의 오브젝트가 새로 만들어진다.
    /// </summary>
    public static void EndRun()
    {
        foreach (GameObject go in runObjects)
        {
            if (go != null) Destroy(go);
        }
        runObjects.Clear();

        // 메뉴(timeScale 0)나 인벤토리를 연 채로 끝났을 수 있으므로 전역 상태를 기본값으로 되돌린다.
        Time.timeScale = 1f;
        Inventory.inventoryActivated = false;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public static GameManager Instance
    {
        get
        {
            return instance;
        }
    }
    private void OnEnable()
    {
        Bullet.OnBulletHit += HandleBulletHit;
    }

    private void OnDisable()
    {
        Bullet.OnBulletHit -= HandleBulletHit;
    }

    // Start is called before the first frame update
    void Start()
    {
        Cursor.lockState = CursorLockMode.Locked;;
        UIManager.Instance.UpdateMoneyText(money);

        BossEnemy.OnBossDeath += BossDeath;
        Player.OnPlayerDeath += PlayerDeath;
    }

    // Update is called once per frame
    void Update()
    {
        if (isOpenInventory || isMenuOpen)
        {
            Cursor.lockState = CursorLockMode.None;
            canPlayerMove = false;
        }   
        else
        {
            Cursor.lockState = CursorLockMode.Locked;
            canPlayerMove = true;
        }
    }

    private void HandleBulletHit(Vector3 hitPosition)
    {
        if (hitParticle != null)
        {
            ParticleSystem hitParticleInstance = Instantiate(hitParticle, hitPosition, Quaternion.identity);
            ParticleSystem particleSystem = hitParticleInstance.GetComponent<ParticleSystem>();
            if (particleSystem != null)
            {
                particleSystem.Play();
                Destroy(hitParticleInstance, particleSystem.main.duration);
            }
        }

        UIManager.Instance.ShowDamageText(hitPosition, bulletDamage);
    }

    // MakeRandomPosition 함수는 UIManager로 이동됨 -> 제거
    // private Vector3 MakeRandomPosition(Vector3 textPosition) ...

    private void BossDeath()
    {
        EndRunAfterDelay("ClearScene", clearDelay);
    }

    private void PlayerDeath()
    {
        isPlayerAlive = false;
        EndRunAfterDelay("GameOverScene", gameOverDelay);
    }

    // 씬 전환 경로를 이곳 하나로 모은다. 먼저 들어온 결과(사망/클리어)만 처리한다.
    private void EndRunAfterDelay(string sceneName, float delay)
    {
        if (isRunEnding) return;
        isRunEnding = true;
        StartCoroutine(EndRunRoutine(sceneName, delay));
    }

    private IEnumerator EndRunRoutine(string sceneName, float delay)
    {
        // 메뉴가 열려 timeScale이 0이어도 진행되도록 실시간으로 기다린다.
        yield return new WaitForSecondsRealtime(delay);

        // 파괴는 프레임 끝에 일어나므로 같은 프레임에 씬 로드를 요청해도 안전하다.
        EndRun();
        SceneManager.LoadScene(sceneName);
    }

    /// <summary>
    /// 보스 씬으로 이동한다. 포탈과 BossScene 단독 실행(BossSceneBootstrap)이 같은 경로를 쓰도록 한 곳에 둔다.
    /// 플레이어·HUD·매니저는 KeepForRun으로 유지되므로 보스와 드론만 새 씬에서 만든다.
    /// </summary>
    public void TravelToBossScene(Player traveler)
    {
        if (traveler == null || bossSceneTraveler != null) return; // 이미 이동 중이면 무시
        bossSceneTraveler = traveler;
        SceneManager.sceneLoaded += OnBossSceneLoaded;
        SceneManager.LoadScene(BossSceneName);
    }

    private void OnBossSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != BossSceneName) return;
        // 한 번 처리한 뒤 바로 해제한다. 남겨 두면 재시작 후 보스가 중복 생성된다.
        SceneManager.sceneLoaded -= OnBossSceneLoaded;

        Player traveler = bossSceneTraveler;
        bossSceneTraveler = null;
        if (traveler == null) return;

        SpawnManager.Instance.InitializeBoss(traveler.transform);
        // 드론은 씬과 함께 파괴되므로 보유 수만큼 보스 씬에서 다시 만든다.
        SpawnManager.Instance.SetDrone(SpawnManager.Instance.GetDroneCount(), traveler);
    }

    /// <summary>
    /// 필드 씬을 막 불러온 상태에서 플레이어가 준비되면 보스 씬으로 보낸다. BossScene 단독 실행 전용.
    /// Player는 Start에서 등록되므로 sceneLoaded 시점에는 아직 없어 한 프레임 이상 기다린다.
    /// </summary>
    public void TravelToBossSceneWhenReady()
    {
        StartCoroutine(TravelWhenPlayerReady());
    }

    private IEnumerator TravelWhenPlayerReady()
    {
        while (Player == null) yield return null;
        TravelToBossScene(Player);
    }

    public void IncreaseMoney(int price)
    {
        money += price;
        UIManager.Instance.UpdateMoneyText(money);
    }

    public void DecreaseMoney(int price)
    {
        money -= price;
        UIManager.Instance.UpdateMoneyText(money);
    }

    public void UpdateMoney()
    {
        UIManager.Instance.UpdateMoneyText(money);
    }  
}
