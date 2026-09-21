using System.Collections;
using System.Linq;
using UnityEngine;

public class CharacterAnimation : MonoBehaviour
{
    private const float FramesPerSecond = 12f;

    private SpriteRenderer spriteRenderer;
    private Animator animator;
    private Vector2 input;
    private bool isMoving;
    private Coroutine idleCoroutine;
    private Sprite[] walkFront = new Sprite[0];
    private Sprite[] walkBack = new Sprite[0];
    private Sprite[] walkSide = new Sprite[0];
    private Sprite[] reading = new Sprite[0];
    private Sprite[] cleaning = new Sprite[0];
    private Sprite[] activeFrames = new Sprite[0];
    private int frameIndex;
    private float frameTimer;
    private IdleAction idleAction;

    private enum IdleAction
    {
        None,
        Reading,
        Cleaning
    }

    private void Start()
    {
        EnsureComponents();
        ReloadAppearance();
        StartIdleRoutine();
    }

    private void Update()
    {
        input.x = Input.GetAxis("Horizontal");
        input.y = Input.GetAxis("Vertical");
        isMoving = input.sqrMagnitude > 0.01f;

        if (isMoving)
        {
            StopIdleRoutine();
            idleAction = IdleAction.None;
            transform.position += (Vector3)input.normalized * Time.deltaTime;
            SelectMovementFrames();
        }
        else
        {
            StartIdleRoutine();
            SelectIdleFrames();
        }

        AdvanceFrame();
    }

    public void ReloadAppearance()
    {
        EnsureComponents();
        Character character = GameManager.Instance == null ? null : GameManager.Instance.curCharacter;
        if (character == null || spriteRenderer == null)
        {
            return;
        }

        string folder = character.gender == "소녀" ? "Female" : "Male";
        string appearanceName = CharacterAppearence.GetResourceAppearanceName(character);
        string resourceRoot = "Character/Player/" + folder + "/" + appearanceName;

        walkFront = LoadFrames(resourceRoot + "WalkFront");
        walkBack = LoadFrames(resourceRoot + "WalkBack");
        walkSide = LoadFrames(resourceRoot + "WalkSide");
        reading = LoadFrames(resourceRoot + "Reading");
        cleaning = LoadFrames(resourceRoot + "Cleaning");
        idleAction = IdleAction.None;
        SetActiveFrames(walkFront);
    }

    private void EnsureComponents()
    {
        if (spriteRenderer == null)
        {
            spriteRenderer = GetComponent<SpriteRenderer>();
        }

        if (animator == null)
        {
            animator = GetComponent<Animator>();
        }

        if (animator != null)
        {
            // A single adult-female controller was previously assigned in Main.
            // Frame animation keeps all genders and age stages on their own sheets.
            animator.enabled = false;
        }
    }

    private static Sprite[] LoadFrames(string resourcePath)
    {
        return Resources.LoadAll<Sprite>(resourcePath)
            .OrderBy(GetFrameIndex)
            .ToArray();
    }

    private static int GetFrameIndex(Sprite sprite)
    {
        if (sprite == null || string.IsNullOrEmpty(sprite.name))
        {
            return int.MaxValue;
        }

        int separatorIndex = sprite.name.LastIndexOf('_');
        int parsedIndex;
        return separatorIndex >= 0 &&
               int.TryParse(sprite.name.Substring(separatorIndex + 1), out parsedIndex)
            ? parsedIndex
            : int.MaxValue;
    }

    private void SelectMovementFrames()
    {
        if (Mathf.Abs(input.x) > Mathf.Abs(input.y))
        {
            if (spriteRenderer != null)
            {
                spriteRenderer.flipX = input.x > 0f;
            }

            SetActiveFrames(walkSide);
            return;
        }

        if (spriteRenderer != null)
        {
            spriteRenderer.flipX = false;
        }

        SetActiveFrames(input.y > 0f ? walkBack : walkFront);
    }

    private void SelectIdleFrames()
    {
        if (spriteRenderer != null)
        {
            spriteRenderer.flipX = false;
        }

        switch (idleAction)
        {
            case IdleAction.Reading:
                SetActiveFrames(reading);
                break;
            case IdleAction.Cleaning:
                SetActiveFrames(cleaning);
                break;
            default:
                SetActiveFrames(walkFront);
                frameIndex = 0;
                frameTimer = 0f;
                ShowCurrentFrame();
                break;
        }
    }

    private void SetActiveFrames(Sprite[] frames)
    {
        if (frames == null || frames.Length == 0)
        {
            return;
        }

        if (ReferenceEquals(activeFrames, frames))
        {
            return;
        }

        activeFrames = frames;
        frameIndex = 0;
        frameTimer = 0f;
        ShowCurrentFrame();
    }

    private void AdvanceFrame()
    {
        bool shouldAnimate = isMoving || idleAction != IdleAction.None;
        if (!shouldAnimate || activeFrames == null || activeFrames.Length == 0)
        {
            return;
        }

        frameTimer += Time.deltaTime;
        float secondsPerFrame = 1f / FramesPerSecond;
        while (frameTimer >= secondsPerFrame)
        {
            frameTimer -= secondsPerFrame;
            frameIndex = (frameIndex + 1) % activeFrames.Length;
            ShowCurrentFrame();
        }
    }

    private void ShowCurrentFrame()
    {
        if (spriteRenderer == null || activeFrames == null || activeFrames.Length == 0)
        {
            return;
        }

        frameIndex = Mathf.Clamp(frameIndex, 0, activeFrames.Length - 1);
        spriteRenderer.sprite = activeFrames[frameIndex];
    }

    private void StartIdleRoutine()
    {
        if (idleCoroutine == null && isActiveAndEnabled)
        {
            idleCoroutine = StartCoroutine(RandomIdleAnimation());
        }
    }

    private void StopIdleRoutine()
    {
        if (idleCoroutine == null)
        {
            return;
        }

        StopCoroutine(idleCoroutine);
        idleCoroutine = null;
    }

    private IEnumerator RandomIdleAnimation()
    {
        yield return new WaitForSeconds(10f);

        while (!isMoving)
        {
            idleAction = Random.value < 0.5f ? IdleAction.Reading : IdleAction.Cleaning;
            frameIndex = 0;
            frameTimer = 0f;
            yield return new WaitForSeconds(Random.Range(3f, 5f));

            idleAction = IdleAction.None;
            frameIndex = 0;
            frameTimer = 0f;
            yield return new WaitForSeconds(Random.Range(3f, 5f));
        }

        idleCoroutine = null;
    }

    private void OnDisable()
    {
        StopIdleRoutine();
    }
}
