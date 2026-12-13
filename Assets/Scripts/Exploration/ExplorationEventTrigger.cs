using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// An event is assigned once when the random map is built, before showing a known NPC marker.
/// Walking into the building opens that same event; it never rolls another NPC.
/// </summary>
public sealed class ExplorationEventTrigger : MonoBehaviour
{
    public ExplorationEventDefinition AssignedEvent { get; private set; }
    public string RewardId { get; private set; }
    public bool ShowsKnownNpc { get; private set; }

    private Character character;
    private GameObject marker;

    public void Initialize(ExplorationEventDefinition definition, Character owner)
    {
        AssignedEvent = definition;
        character = owner;
        RewardId = Guid.NewGuid().ToString("N");
        if (marker != null)
        {
            marker.SetActive(false);
            Destroy(marker);
            marker = null;
        }
        RefreshMarker();
    }

    private void Update()
    {
        if (AssignedEvent == null) return;
        bool known = ExplorationStoryCatalog.HasMetNpc(character, AssignedEvent.npcId);
        if (known != ShowsKnownNpc) RefreshMarker();
    }

    public void RefreshMarker()
    {
        ShowsKnownNpc = AssignedEvent != null &&
                        ExplorationStoryCatalog.HasMetNpc(character, AssignedEvent.npcId);
        if (!ShowsKnownNpc)
        {
            if (marker != null) marker.SetActive(false);
            return;
        }
        if (marker == null) BuildMarker(ExplorationStoryCatalog.GetNpc(AssignedEvent.npcId));
        marker.SetActive(true);
    }

    private void BuildMarker(NpcDefinition npc)
    {
        marker = new GameObject("KnownNpcMarker", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        RectTransform rect = marker.GetComponent<RectTransform>();
        rect.SetParent(transform, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 0f);
        rect.anchoredPosition = new Vector2(0f, 8f);
        rect.sizeDelta = new Vector2(88f, 88f);
        Image image = marker.GetComponent<Image>();
        image.raycastTarget = false;
        image.preserveAspect = true;
        Sprite portrait = string.IsNullOrEmpty(npc.portraitResourcePath)
            ? null : Resources.Load<Sprite>(npc.portraitResourcePath);
        if (portrait != null)
        {
            image.sprite = portrait;
            image.color = Color.white;
            return;
        }

        // Text only until the user supplies approved portraits. No generated art is loaded.
        image.color = new Color(0.15f, 0.11f, 0.24f, 0.96f);
        GameObject textObject = new GameObject("Name", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        RectTransform textRect = textObject.GetComponent<RectTransform>();
        textRect.SetParent(rect, false);
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(3f, 3f);
        textRect.offsetMax = new Vector2(-3f, -3f);
        Text label = textObject.GetComponent<Text>();
        label.font = Resources.Load<Font>("Font/PF스타더스트S") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.text = npc.name;
        label.fontSize = 22;
        label.alignment = TextAnchor.MiddleCenter;
        label.color = Color.white;
        label.raycastTarget = false;
    }
}
