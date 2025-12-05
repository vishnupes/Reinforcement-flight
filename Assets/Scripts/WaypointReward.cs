using UnityEngine;

public class WaypointReward : MonoBehaviour
{
    [Header("Reward Settings")]
    [SerializeField] private float rewardAmount = 10f;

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

            // Hide the waypoint visual (will be respawned by agent on episode reset)
            if (visualChild != null)
            {
                visualChild.SetActive(false);
            }
            else if (meshRenderer != null)
            {
                meshRenderer.enabled = false;
            }
        }
    }

    // Manual respawn for training setup - resets to original position instantly
    public void Respawn()
    {
        // Cancel any pending respawn invokes
        CancelInvoke();
        
        // Ensure we have captured the start position
        if (!isInitialized)
        {
            startPosition = transform.position;
            startRotation = transform.rotation;
            isInitialized = true;
        }
        
        // Reset to original position instantly (no delay)
        transform.position = startPosition;
        transform.rotation = startRotation;
        gameObject.SetActive(true);
        
        // Show the visual child immediately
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
