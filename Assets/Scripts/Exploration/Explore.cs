using UnityEngine;
using UnityEngine.EventSystems;

public class Explore : MonoBehaviour
{
    public float moveSpeed = 3f;
    public float swipeMoveDuration = 0.15f;
    public float minimumSwipeDistance = 30f;

    private Vector2 touchStartPosition;
    private Vector2 desiredDirection;
    private Vector2 swipeDirection;
    private float swipeEndTime;
    private bool touchStartedOverUi;
    private bool isEventActive;
    private Rigidbody2D body;
    private CharacterSpriteAnimation spriteAnimation;

    private void Start()
    {
        if (GameManager.Instance != null)
        {
            GameManager.Instance.BeginExplorationRun();
        }

        body = GetComponent<Rigidbody2D>();
        spriteAnimation = GetComponent<CharacterSpriteAnimation>();
        if (spriteAnimation == null) spriteAnimation = gameObject.AddComponent<CharacterSpriteAnimation>();

        SpriteRenderer playerRenderer = GetComponent<SpriteRenderer>();
        ApplyPlayerAppearance(playerRenderer);
        if (playerRenderer != null)
        {
            playerRenderer.sortingLayerName = "Default";
            playerRenderer.sortingOrder = 10;
        }
    }

    private void ApplyPlayerAppearance(SpriteRenderer playerRenderer)
    {
        Character character = GameManager.Instance == null ? null : GameManager.Instance.curCharacter;
        if (character == null || playerRenderer == null)
        {
            return;
        }

        if (!spriteAnimation.LoadAppearance(character))
        {
            Debug.LogWarning("No exploration sprite was found for " +
                             CharacterAppearence.GetResourceAppearanceName(character) + ".");
        }
    }

    private void Update()
    {
        if (isEventActive)
        {
            desiredDirection = Vector2.zero;
            UpdateAnimation(Vector2.zero);
            return;
        }

        ReadTouchInput();
        Vector2 keyboardDirection = new Vector2(
            Input.GetAxisRaw("Horizontal"),
            Input.GetAxisRaw("Vertical")).normalized;

        desiredDirection = keyboardDirection != Vector2.zero
            ? keyboardDirection
            : Time.unscaledTime < swipeEndTime ? swipeDirection : Vector2.zero;
        UpdateAnimation(desiredDirection);
    }

    private void FixedUpdate()
    {
        if (body == null)
        {
            return;
        }

        Vector2 velocity = isEventActive ? Vector2.zero : desiredDirection * moveSpeed;
        Vector2 nextPosition = body.position + velocity * Time.fixedDeltaTime;
        if (velocity != Vector2.zero && CreateMap.Active != null && !CreateMap.Active.IsWalkable(nextPosition))
        {
            velocity = Vector2.zero;
        }

        body.velocity = velocity;
    }

    private void ReadTouchInput()
    {
        if (Input.touchCount == 0)
        {
            return;
        }

        Touch touch = Input.GetTouch(0);
        if (touch.phase == TouchPhase.Began)
        {
            touchStartPosition = touch.position;
            touchStartedOverUi = EventSystem.current != null &&
                                 EventSystem.current.IsPointerOverGameObject(touch.fingerId);
        }
        else if (touch.phase == TouchPhase.Ended && !touchStartedOverUi)
        {
            Vector2 delta = touch.position - touchStartPosition;
            if (delta.magnitude < minimumSwipeDistance)
            {
                return;
            }

            swipeDirection = Mathf.Abs(delta.x) > Mathf.Abs(delta.y)
                ? (delta.x > 0 ? Vector2.right : Vector2.left)
                : (delta.y > 0 ? Vector2.up : Vector2.down);
            swipeEndTime = Time.unscaledTime + swipeMoveDuration;
        }
    }

    private void UpdateAnimation(Vector2 direction)
    {
        if (spriteAnimation == null)
        {
            return;
        }

        spriteAnimation.PlayMovement(direction);
        spriteAnimation.Advance(Time.deltaTime);
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (!isEventActive && collision.CompareTag("Event"))
        {
            BeginEvent();
            GameObject eventManager = GameObject.FindWithTag("EventManager");
            EventPanel panel = eventManager == null ? null : eventManager.GetComponent<EventPanel>();
            if (panel == null)
            {
                Debug.LogError("EventManager or EventPanel is missing.");
                EndEvent();
                return;
            }

            ExplorationEventTrigger trigger = collision.GetComponent<ExplorationEventTrigger>();
            ExplorationEventDefinition definition = trigger == null
                ? (GameManager.Instance == null ? null : GameManager.Instance.SelectExplorationEvent())
                : trigger.AssignedEvent;
            string rewardId = trigger == null ? System.Guid.NewGuid().ToString("N") : trigger.RewardId;
            if (panel.TryOpenEventPanel(definition, rewardId))
            {
                // Assignment is fixed at map generation, so the marker and event always match.
                collision.gameObject.SetActive(false);
            }
            else
            {
                EndEvent();
            }
        }
    }

    public void BeginEvent()
    {
        isEventActive = true;
        desiredDirection = Vector2.zero;
        swipeEndTime = 0f;
        if (body != null)
        {
            body.velocity = Vector2.zero;
        }
        UpdateAnimation(Vector2.zero);
    }

    public void EndEvent()
    {
        isEventActive = false;
    }

    private void OnDisable()
    {
        if (body != null)
        {
            body.velocity = Vector2.zero;
        }
    }
}
