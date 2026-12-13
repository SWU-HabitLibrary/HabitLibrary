using System.Collections;
using UnityEngine;

public class CharacterAnimation : MonoBehaviour
{
    private CharacterSpriteAnimation spriteAnimation;
    private bool isMoving;
    private Coroutine idleCoroutine;
    private CharacterIdleAction idleAction;

    private void Start()
    {
        ReloadAppearance();
        StartIdleRoutine();
    }

    private void Update()
    {
        Vector2 input = new Vector2(Input.GetAxis("Horizontal"), Input.GetAxis("Vertical"));
        isMoving = input.sqrMagnitude > 0.01f;
        if (isMoving)
        {
            StopIdleRoutine();
            idleAction = CharacterIdleAction.None;
            transform.position += (Vector3)input.normalized * Time.deltaTime;
            spriteAnimation.PlayMovement(input);
        }
        else
        {
            StartIdleRoutine();
            spriteAnimation.PlayIdle(idleAction);
        }
        spriteAnimation.Advance(Time.deltaTime);
    }

    public void ReloadAppearance()
    {
        if (spriteAnimation == null)
        {
            spriteAnimation = GetComponent<CharacterSpriteAnimation>();
            if (spriteAnimation == null) spriteAnimation = gameObject.AddComponent<CharacterSpriteAnimation>();
        }
        Character character = GameManager.Instance == null ? null : GameManager.Instance.curCharacter;
        spriteAnimation.LoadAppearance(character);
        idleAction = CharacterIdleAction.None;
    }

    private void StartIdleRoutine()
    {
        if (idleCoroutine == null && isActiveAndEnabled)
            idleCoroutine = StartCoroutine(RandomIdleAnimation());
    }

    private void StopIdleRoutine()
    {
        if (idleCoroutine == null) return;
        StopCoroutine(idleCoroutine);
        idleCoroutine = null;
    }

    private IEnumerator RandomIdleAnimation()
    {
        yield return new WaitForSeconds(10f);
        while (!isMoving)
        {
            idleAction = Random.value < 0.5f ? CharacterIdleAction.Reading : CharacterIdleAction.Cleaning;
            yield return new WaitForSeconds(Random.Range(3f, 5f));
            idleAction = CharacterIdleAction.None;
            yield return new WaitForSeconds(Random.Range(3f, 5f));
        }
        idleCoroutine = null;
    }

    private void OnDisable()
    {
        StopIdleRoutine();
        idleAction = CharacterIdleAction.None;
    }
}
