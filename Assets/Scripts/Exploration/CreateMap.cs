using System.Collections.Generic;
using UnityEngine;

public class CreateMap : MonoBehaviour
{
    public static CreateMap Active { get; private set; }

    public GameObject player;
    public Sprite[] roadSprites;
    public Sprite[] mountainSprites;
    public Sprite[] treeSprites;
    public int mapWidth = 100;
    public int mapHeight = 100;
    public float tileSpacing = 1f;
    public float obstaclePlacementChance = 0.05f;
    public int maxPathLength = 1000;
    public float scaleFactor = 3f;
    public RectTransform mapRect;
    public GameObject mapParent;

    private bool[,] maze;
    private RectTransform surface;

    private void Awake()
    {
        Active = this;
    }

    private void OnDestroy()
    {
        if (Active == this)
        {
            Active = null;
        }
    }

    private void Start()
    {
        surface = GetComponent<RectTransform>();
        mapWidth = Mathf.Max(3, mapWidth);
        mapHeight = Mathf.Max(3, mapHeight);
        scaleFactor = Mathf.Max(0.01f, scaleFactor);
        maze = new bool[mapWidth, mapHeight];

        GenerateSparseMaze();
        PlaceRoadAndObstacles();
        PositionPlayerAndEvents();
    }

    public bool IsWalkable(Vector2 worldPosition)
    {
        if (maze == null || surface == null)
        {
            return true;
        }

        Vector2 localPosition = surface.InverseTransformPoint(worldPosition);
        Vector2 mapSize = surface.rect.size;
        float stepX = mapSize.x / mapWidth * scaleFactor * tileSpacing;
        float stepY = mapSize.y / mapHeight * scaleFactor * tileSpacing;
        int x = Mathf.RoundToInt((localPosition.x + mapSize.x / 2f) / stepX - 0.5f);
        int y = Mathf.RoundToInt((localPosition.y + mapSize.y / 2f) / stepY - 0.5f);

        return x >= 0 && x < mapWidth && y >= 0 && y < mapHeight && maze[x, y];
    }

    private void PositionPlayerAndEvents()
    {
        List<Vector2Int> roadTiles = new List<Vector2Int>();
        for (int x = 0; x < mapWidth; x++)
        {
            for (int y = 0; y < mapHeight; y++)
            {
                if (maze[x, y])
                {
                    roadTiles.Add(new Vector2Int(x, y));
                }
            }
        }

        if (roadTiles.Count == 0)
        {
            return;
        }

        Shuffle(roadTiles);
        int tileIndex = 0;
        if (player != null)
        {
            Vector2Int startTile = roadTiles[tileIndex++];
            player.transform.position = CellToWorld(startTile.x, startTile.y);
            player.transform.SetParent(transform, true);
        }

        GameObject[] eventObjects = GameObject.FindGameObjectsWithTag("Event");
        HashSet<string> reservedEventIds = new HashSet<string>();
        Character character = GameManager.Instance == null ? null : GameManager.Instance.curCharacter;
        foreach (GameObject eventObject in eventObjects)
        {
            if (tileIndex >= roadTiles.Count)
            {
                break;
            }

            Vector2Int eventTile = roadTiles[tileIndex++];
            eventObject.transform.position = CellToWorld(eventTile.x, eventTile.y);
            ExplorationEventDefinition assignedEvent = ExplorationStoryCatalog.SelectEvent(character, reservedEventIds);
            if (assignedEvent == null)
            {
                eventObject.SetActive(false);
                continue;
            }
            reservedEventIds.Add(assignedEvent.id);
            ExplorationEventTrigger trigger = eventObject.GetComponent<ExplorationEventTrigger>();
            if (trigger == null) trigger = eventObject.AddComponent<ExplorationEventTrigger>();
            trigger.Initialize(assignedEvent, character);
        }
    }

    private static void Shuffle(List<Vector2Int> values)
    {
        for (int i = values.Count - 1; i > 0; i--)
        {
            int swapIndex = Random.Range(0, i + 1);
            Vector2Int temporary = values[i];
            values[i] = values[swapIndex];
            values[swapIndex] = temporary;
        }
    }

    private void GenerateSparseMaze()
    {
        Stack<Vector2Int> stack = new Stack<Vector2Int>();
        Vector2Int startPosition = new Vector2Int(1, 1);
        stack.Push(startPosition);
        maze[startPosition.x, startPosition.y] = true;

        int pathLength = 0;
        while (stack.Count > 0 && pathLength < maxPathLength)
        {
            Vector2Int current = stack.Pop();
            List<Vector2Int> neighbors = GetUnvisitedNeighbors(current);
            if (neighbors.Count == 0)
            {
                continue;
            }

            stack.Push(current);
            Vector2Int chosenNeighbor = neighbors[Random.Range(0, neighbors.Count)];
            if (!CanCarvePath(chosenNeighbor))
            {
                continue;
            }

            Vector2Int wall = (current + chosenNeighbor) / 2;
            maze[chosenNeighbor.x, chosenNeighbor.y] = true;
            maze[wall.x, wall.y] = true;
            pathLength++;
            stack.Push(chosenNeighbor);
        }
    }

    private bool CanCarvePath(Vector2Int position)
    {
        int connectedPaths = 0;
        if (position.y + 1 < mapHeight && maze[position.x, position.y + 1]) connectedPaths++;
        if (position.y - 1 >= 0 && maze[position.x, position.y - 1]) connectedPaths++;
        if (position.x - 1 >= 0 && maze[position.x - 1, position.y]) connectedPaths++;
        if (position.x + 1 < mapWidth && maze[position.x + 1, position.y]) connectedPaths++;
        return connectedPaths < 2;
    }

    private List<Vector2Int> GetUnvisitedNeighbors(Vector2Int cell)
    {
        List<Vector2Int> neighbors = new List<Vector2Int>();
        Vector2Int[] directions =
        {
            Vector2Int.up * 2,
            Vector2Int.down * 2,
            Vector2Int.left * 2,
            Vector2Int.right * 2
        };

        foreach (Vector2Int direction in directions)
        {
            Vector2Int neighbor = cell + direction;
            if (neighbor.x > 0 && neighbor.x < mapWidth - 1 &&
                neighbor.y > 0 && neighbor.y < mapHeight - 1 &&
                !maze[neighbor.x, neighbor.y])
            {
                neighbors.Add(neighbor);
            }
        }

        return neighbors;
    }

    private void PlaceRoadAndObstacles()
    {
        if (surface == null || mapParent == null)
        {
            Debug.LogError("Map surface or map parent is missing.");
            return;
        }

        for (int x = 0; x < mapWidth; x++)
        {
            for (int y = 0; y < mapHeight; y++)
            {
                Vector2 localPosition = CellToLocal(x, y);
                if (maze[x, y])
                {
                    PlaceRoadTile(x, y, localPosition);
                }
                else if (Random.value < obstaclePlacementChance)
                {
                    CreateObstacleTile(localPosition);
                }
            }
        }
    }

    private Vector2 CellToLocal(int x, int y)
    {
        Vector2 mapSize = surface.rect.size;
        float stepX = mapSize.x / mapWidth * scaleFactor * tileSpacing;
        float stepY = mapSize.y / mapHeight * scaleFactor * tileSpacing;
        return new Vector2(
            -mapSize.x / 2f + (x + 0.5f) * stepX,
            -mapSize.y / 2f + (y + 0.5f) * stepY);
    }

    private Vector3 CellToWorld(int x, int y)
    {
        return surface.TransformPoint(CellToLocal(x, y));
    }

    private void PlaceRoadTile(int x, int y, Vector2 localPosition)
    {
        GameObject tile = CreateTileObject("RoadTile", localPosition);
        SpriteRenderer renderer = tile.AddComponent<SpriteRenderer>();
        renderer.sprite = DetermineSprite(x, y);
        ScaleToCell(tile.transform, renderer.sprite, 1f);
    }

    private Sprite DetermineSprite(int x, int y)
    {
        bool up = y + 1 < mapHeight && maze[x, y + 1];
        bool down = y - 1 >= 0 && maze[x, y - 1];
        bool left = x - 1 >= 0 && maze[x - 1, y];
        bool right = x + 1 < mapWidth && maze[x + 1, y];

        if (up && down && !left && !right) return GetRoadSprite(Random.Range(3, 5));
        if (!up && !down && left && right) return GetRoadSprite(Random.Range(1, 7) == 1 ? 1 : 6);
        if (up && left && !down && !right) return GetRoadSprite(7);
        if (up && right && !down && !left) return GetRoadSprite(5);
        if (down && left && !up && !right) return GetRoadSprite(2);
        if (down && right && !up && !left) return GetRoadSprite(0);

        // Intersections and dead ends use the neutral road sprite.
        return GetRoadSprite(8);
    }

    private Sprite GetRoadSprite(int index)
    {
        if (roadSprites == null || roadSprites.Length == 0)
        {
            return null;
        }

        return roadSprites[Mathf.Clamp(index, 0, roadSprites.Length - 1)];
    }

    private void CreateObstacleTile(Vector2 localPosition)
    {
        Sprite[] candidates = Random.value > 0.5f ? mountainSprites : treeSprites;
        if (candidates == null || candidates.Length == 0)
        {
            return;
        }

        GameObject tile = CreateTileObject("ObstacleTile", localPosition);
        SpriteRenderer renderer = tile.AddComponent<SpriteRenderer>();
        renderer.sprite = candidates[Random.Range(0, candidates.Length)];
        ScaleToCell(tile.transform, renderer.sprite, 1.5f);
    }

    private GameObject CreateTileObject(string objectName, Vector2 localPosition)
    {
        GameObject tile = new GameObject(objectName);
        int mazeLayer = LayerMask.NameToLayer("Maze");
        if (mazeLayer >= 0)
        {
            tile.layer = mazeLayer;
        }
        tile.transform.SetParent(mapParent.transform, false);
        tile.transform.localPosition = localPosition;
        return tile;
    }

    private void ScaleToCell(Transform tileTransform, Sprite sprite, float multiplier)
    {
        if (sprite == null)
        {
            return;
        }

        Vector2 mapSize = surface.rect.size;
        float width = mapSize.x / mapWidth * scaleFactor * tileSpacing;
        float height = mapSize.y / mapHeight * scaleFactor * tileSpacing;
        tileTransform.localScale = new Vector3(
            width / sprite.bounds.size.x * multiplier,
            height / sprite.bounds.size.y * multiplier,
            1f);
    }
}
