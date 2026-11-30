using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class Mouse : MonoBehaviour
{

    [SerializeField]
    private float mouseSense = 1;
    private float xAxis;
    private float yAxis;
    [SerializeField]
    private Transform cameraFollowPos;

    public Transform aimPos;
    [SerializeField] private float aimSpeed = 20;
    [SerializeField] private LayerMask aimMask;

    // Update is called once per frame
    void Update()
    {
        if (!GameManager.Instance.canPlayerMove) return;
        // 마우스 이동량은 GetAxis와 GetAxisRaw가 같은 값이므로 InputManager 값을 그대로 쓴다.
        xAxis += InputManager.Instance.MouseX * mouseSense;
        yAxis -= InputManager.Instance.MouseY * mouseSense;
        yAxis = Mathf.Clamp(yAxis, -80, 80);

        Vector2 screenCenter = new Vector2(Screen.width / 2, Screen.height / 2);
        Ray ray = Camera.main.ScreenPointToRay(screenCenter);

        if (Physics.Raycast(ray, out RaycastHit hit, Mathf.Infinity, aimMask))
           aimPos.position = Vector3.Lerp(aimPos.position, hit.point, aimSpeed * Time.deltaTime);

    }

    private void LateUpdate()
    {
        cameraFollowPos.localEulerAngles = new Vector3(yAxis, cameraFollowPos.localEulerAngles.y, cameraFollowPos.localEulerAngles.z);
        transform.eulerAngles = new Vector3(transform.eulerAngles.x, xAxis, transform.eulerAngles.z);
    }
}
