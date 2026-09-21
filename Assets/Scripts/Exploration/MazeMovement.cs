using UnityEngine;

public class MazeMovement : MonoBehaviour
{
    public Transform player;
    public RectTransform maze;
    public RectTransform mapUI;
    public float movementScale = 30f;
    public bool moveMazeWithPlayer;

    private Vector2 previousPlayerPosition;

    private void Start()
    {
        if (player != null)
        {
            previousPlayerPosition = player.position;
        }
    }

    private void Update()
    {
        // FollowPlayer already follows the character in the current scene. This
        // optional mode remains available for a UI-only map without double motion.
        if (!moveMazeWithPlayer || player == null || maze == null)
        {
            return;
        }

        Vector2 playerDelta = (Vector2)player.position - previousPlayerPosition;
        maze.anchoredPosition -= playerDelta * movementScale;
        previousPlayerPosition = player.position;
    }
}
