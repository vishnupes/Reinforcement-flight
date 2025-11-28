using UnityEngine;

public class WaypointReward : MonoBehaviour
{
    [Header("Reward Settings")]
    [SerializeField] private float rewardAmount = 10f;
    [SerializeField] private bool respawnAfterCollection = true;
    [SerializeField] private float respawnDelay = 2f;
    [SerializeField] private Vector3 respawnAreaMin = new Vector3(-100, 10, -100);
    [SerializeField] private Vector3 respawnAreaMax = new Vector3(100, 50, 100);

    [Header("Visual Settings")]
    [SerializeField] private Color waypointColor = Color.green;
    [SerializeField] private float glowIntensity = 2f;
    [SerializeField] private float rotationSpeed = 50f;

    private MeshRenderer meshRenderer;
    private Material waypointMaterial;
    private bool isCollected = false;
    private Vector3 startPosition;
    private Quaternion startRotation;
    private bool isInitialized = false;
    private GameObject visualChild;

    void Awake()
    {
        // Store original position early (before any Reset calls)
        startPosition = transform.position;
        startRotation = transform.rotation;
        isInitialized = true;
    }

    void Start()
    {
        SetupVisuals();
    }

    void Update()
    {
        if (isCollected) return;
        // Rotate only the visual child, not the parent transform
        if (visualChild != null)
        {
            visualChild.transform.Rotate(Vector3.up, rotationSpeed * Time.deltaTime);
        }
    }

    void SetupVisuals()
    {
        // Check if mesh renderer exists on this object
        meshRenderer = GetComponent<MeshRenderer>();
        
        if (meshRenderer == null)
        {
            // Create a child GameObject for the visual mesh
            visualChild = new GameObject("WaypointVisual");
            visualChild.transform.SetParent(transform);
            visualChild.transform.localPosition = Vector3.zero;
            visualChild.transform.localRotation = Quaternion.identity;
            visualChild.transform.localScale = Vector3.one;
            
            // Add mesh components to child
            meshRenderer = visualChild.AddComponent<MeshRenderer>();
            MeshFilter meshFilter = visualChild.AddComponent<MeshFilter>();
            meshFilter.mesh = CreateSphereMesh();
        }
        else
        {
            // Mesh renderer already exists on parent, move it to child
            visualChild = new GameObject("WaypointVisual");
            visualChild.transform.SetParent(transform);
            visualChild.transform.localPosition = Vector3.zero;
            visualChild.transform.localRotation = Quaternion.identity;
            visualChild.transform.localScale = Vector3.one;
            
            // Move existing mesh filter and renderer to child
            MeshFilter existingFilter = GetComponent<MeshFilter>();
            if (existingFilter != null)
            {
                MeshFilter newFilter = visualChild.AddComponent<MeshFilter>();
                newFilter.mesh = existingFilter.mesh;
                Destroy(existingFilter);
            }
            
            MeshRenderer newRenderer = visualChild.AddComponent<MeshRenderer>();
            newRenderer.material = meshRenderer.material;
            Destroy(meshRenderer);
            meshRenderer = newRenderer;
        }

        // Create emission material for glow effect
        waypointMaterial = new Material(Shader.Find("Standard"));
        waypointMaterial.color = waypointColor;
        waypointMaterial.EnableKeyword("_EMISSION");
        waypointMaterial.SetColor("_EmissionColor", waypointColor * glowIntensity);
        meshRenderer.material = waypointMaterial;
    }
    private static Mesh cachedSphereMesh;
    Mesh CreateSphereMesh()
    {
        if (cachedSphereMesh == null)
        {
            cachedSphereMesh = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
        }
        return cachedSphereMesh;
    }

    void OnTriggerEnter(Collider other)
    {
        if (isCollected) return;

        // Check for MoveAgentToGoal
        MoveAgentToGoal agent = other.GetComponent<MoveAgentToGoal>();
        if (agent != null)
        {
            // Award points to the agent
            agent.CollectWaypoint(rewardAmount);
            isCollected = true;

            if (respawnAfterCollection)
            {
                Invoke(nameof(RespawnWaypoint), respawnDelay);
                // Hide the waypoint visual temporarily
                if (visualChild != null)
                {
                    visualChild.SetActive(false);
                }
                else if (meshRenderer != null)
                {
                    meshRenderer.enabled = false;
                }
            }
            else
            {
                gameObject.SetActive(false);
            }
        }
    }

    void RespawnWaypoint()
    {
        // Respawn at random position
        Vector3 newPosition = new Vector3(
            Random.Range(respawnAreaMin.x, respawnAreaMax.x),
            Random.Range(respawnAreaMin.y, respawnAreaMax.y),
            Random.Range(respawnAreaMin.z, respawnAreaMax.z)
        );

        transform.position = newPosition;
        
        // Show the visual child
        if (visualChild != null)
        {
            visualChild.SetActive(true);
        }
        else if (meshRenderer != null)
        {
            meshRenderer.enabled = true;
        }
        isCollected = false;
    }

    // Manual respawn for training setup - resets to original position
    public void Respawn()
    {
        // Ensure we have captured the start position
        if (!isInitialized)
        {
            startPosition = transform.position;
            startRotation = transform.rotation;
            isInitialized = true;
        }
        
        // Reset to original position (not random)
        transform.position = startPosition;
        transform.rotation = startRotation;
        gameObject.SetActive(true);
        
        // Show the visual child
        if (visualChild != null)
        {
            visualChild.SetActive(true);
        }
        else if (meshRenderer != null)
        {
            meshRenderer.enabled = true;
        }
        isCollected = false;
    }
}
