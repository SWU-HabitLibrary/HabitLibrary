using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class FollowPlayer : MonoBehaviour
{
    public Transform player;        // 플레이어 Transform
    public RectTransform mazeRect;  // Maze 이미지의 RectTransform
    public Camera mazeCamera;       // MazeCamera
    public Vector3 offset;          // 카메라와 플레이어 간 거리 (기본 값: 0, 0, -10)
    public float smoothTime = 0.1f; // 카메라 감속 시간 (작을수록 빠르게 따라감)
    private Vector3 velocity = Vector3.zero; // SmoothDamp에 필요한 속도 변수

    void Start()
    {
        // 카메라 초기 설정
        AdjustMazeCameraToUI();
    }

    void LateUpdate()
    {
        if (player != null)
        {
            Vector3 targetPosition = player.position + offset;  // 플레이어 위치 계산

            // 부드럽게 카메라 이동 (SmoothDamp 사용)
            transform.position = Vector3.SmoothDamp(transform.position, targetPosition, ref velocity, smoothTime);
        }
    }

    void AdjustMazeCameraToUI()
    {
        if (mazeRect != null && mazeCamera != null)
        {
            // UI 크기 계산
            float mazeHeightInWorld = mazeRect.rect.height * mazeRect.lossyScale.y;
            float mazeWidthInWorld = mazeRect.rect.width * mazeRect.lossyScale.x;

            // 카메라 크기 설정
            mazeCamera.orthographicSize = mazeHeightInWorld / 2f;

            // 카메라 Aspect Ratio 확인
            mazeCamera.aspect = mazeWidthInWorld / mazeHeightInWorld;

            // 카메라 위치를 Maze 중심으로 조정
            Vector3 mazeCenter = mazeRect.transform.position;
            mazeCamera.transform.position = new Vector3(mazeCenter.x, mazeCenter.y, mazeCamera.transform.position.z);
        }
    }
}