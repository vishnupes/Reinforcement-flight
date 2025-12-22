using UnityEngine;
using Unity.MLAgents;
using Unity.MLAgents.Sensors;
using Unity.MLAgents.Actuators;
using UnityEngine.InputSystem;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(Plane))]
public class MoveAgentToGoal : Agent
{
    [Header("Goal Settings")]
    [SerializeField] private Transform targetTransform; // Optional: single goal target
    [SerializeField] private bool useWaypointSystem = false; // Toggle between single goal and waypoints
    
    [Header("Waypoint System")]
    [SerializeField] private int waypointsCollected = 0;
    [SerializeField] private bool endEpisodeOnAllWaypoints = true;
    private WaypointReward targetWaypoint;
    private WaypointReward[] allWaypoints = new WaypointReward[0];

    // ML-Agent specific parameters
    [Header("Episode Settings")]
    [SerializeField] private float maxDistanceFromStart = 200f;
    [SerializeField] private float timeStepPenalty = -0.001f;
    [SerializeField] private float spawnHeightOffset = 0.1f;
    [SerializeField] private List<Collider> landingGear = new List<Collider>();
    
    [Header("Speed Settings")]
    [Tooltip("0 = no thrust, 1 = full thrust. Controls drone speed.")]
    [SerializeField] [Range(0f, 1f)] private float droneSpeed = 0.7f;
    
    // Reward shaping parameters
    [Header("Reward Shaping")]
    [SerializeField] private float alignmentRewardMultiplier = 0.1f;
    [SerializeField] private float altitudeReward = 0.01f;
    [SerializeField] private float minSafeAltitude = 5f;
    [SerializeField] private float maxGForce = 5f;
    [SerializeField] private float gForcePenalty = -0.05f;
    
    [Header("Debug")]
    [SerializeField] private bool debugMode = false;

    private Rigidbody rb;
    private Plane plane;
    private PlayerController playerController;
    //private AIController aiController;
    private Vector3 startPosition;
    private Quaternion startRotation;
    private int totalWaypointCount = 0; // Cache initial waypoint count

    public override void Initialize()
    {
        // Ensure an AgentObservationSensor exists so heuristic-mode recording captures
        // the same vector observations that CollectObservations() produces.
        var agentObs = GetComponent<AgentObservationSensor>();
        if (agentObs == null)
        {
            agentObs = gameObject.AddComponent<AgentObservationSensor>();
            agentObs.SetAgent(this);
        }

        rb = GetComponent<Rigidbody>();
        plane = GetComponent<Plane>();
        playerController = GetComponent<PlayerController>();
        //aiController = GetComponent<AIController>();

        DisableExternalControllers();
        
        // Capture the actual starting position and rotation from the scene
        startPosition = transform.localPosition;
        startRotation = transform.localRotation;
        
        // Find all waypoints if using waypoint system
        if (useWaypointSystem)
        {
            allWaypoints = FindObjectsByType<WaypointReward>(FindObjectsSortMode.None);
            totalWaypointCount = allWaypoints.Length; // Cache initial count
            if (debugMode)
            {
                Debug.Log($"Found {allWaypoints.Length} waypoints in scene");
            }
        }
        
        // Auto-find landing gear if list is empty
        if (landingGear.Count == 0)
        {
            // Get all colliders in children
            Collider[] allColliders = GetComponentsInChildren<Collider>();
            foreach (var col in allColliders)
            {
                // Look for colliders with "landing" or "gear" or "wheel" in name
                string nameLower = col.gameObject.name.ToLower();
                if (nameLower.Contains("landing") || nameLower.Contains("gear") || nameLower.Contains("wheel"))
                {
                    landingGear.Add(col);
                    if (debugMode)
                    {
                        Debug.Log($"Auto-added landing gear collider: {col.gameObject.name}");
                    }
                }
            }
        }
        
        // Disable HUD components to avoid errors when Plane is disabled
        var hudControllers = FindObjectsByType<HUDPanelController>(FindObjectsSortMode.None);
        foreach (var hud in hudControllers)
        {
            hud.enabled = false;
        }
        
        var planeHUDs = FindObjectsByType<PlaneHUD>(FindObjectsSortMode.None);
        foreach (var hud in planeHUDs)
        {
            hud.enabled = false;
        }
    }

    // Collision detection for goal or waypoints
    private void OnTriggerEnter(Collider other)
    {
        // Check if hit single goal target
        if (!useWaypointSystem && other.transform == targetTransform)
        {
            AddReward(1.0f);
            EndEpisode();
        }
        
        // Check if hit a waypoint (handled by waypoint's own script calling CollectWaypoint)
    }

    // Collision detection for crashes
    private void OnCollisionEnter(Collision collision)
    {
        // Check if ANY contact is NOT with landing gear
        bool hasNonLandingGearContact = false;
        
        for (int i = 0; i < collision.contactCount; i++)
        {
            var contact = collision.contacts[i];
            
            // If this contact is NOT with landing gear, check if it's a crash
            if (!landingGear.Contains(contact.thisCollider))
            {
                // Check if we hit the runway - allow belly scrapes on runway
                if (contact.otherCollider.CompareTag("Runway"))
                {
                    if (debugMode)
                    {
                        Debug.LogWarning($"Belly scrape on runway: {contact.thisCollider.gameObject.name} hit runway (no penalty)");
                    }
                    continue; // Don't count runway scrapes as crashes
                }
                
                // Log what caused the crash for debugging
                if (debugMode)
                {
                    Debug.Log($"CRASH: {contact.thisCollider.gameObject.name} hit {contact.otherCollider.gameObject.name}");
                }
                hasNonLandingGearContact = true;
                break;
            }
        }
        
        // Only crash if there was a non-landing-gear, non-runway contact
        if (hasNonLandingGearContact)
        {
            AddReward(-1.0f);
            EndEpisode();
        }
    }

    // Reset logic for each episode
    public override void OnEpisodeBegin()
    {
        // Disable plane temporarily to prevent physics interactions during reset
        plane.enabled = false;
        
        // Reset plane controls and throttle state
        ForcePlaneIdleState();
        
        // Reset velocities completely
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        
        // Reset to the original scene position and rotation (with slight height offset)
        transform.localPosition = startPosition + Vector3.up * spawnHeightOffset;
        transform.localRotation = startRotation;
        
        // Force rigidbody to sync with transform
        rb.position = transform.position;
        rb.rotation = transform.rotation;
        
        // Clear any forces
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        
        // Reset waypoint system if enabled
        if (useWaypointSystem)
        {
            waypointsCollected = 0;
            
            // Respawn all waypoints (use cached array, don't re-fetch)
            foreach (var waypoint in allWaypoints)
            {
                if (waypoint != null)
                {
                    waypoint.Respawn();
                }
            }
            
            // Find nearest waypoint as initial target
            UpdateTargetWaypoint();
        }
        
        // Use Plane's reset method if available
        var resetMethod = plane.GetType().GetMethod("ResetControls");
        if (resetMethod != null)
        {
            resetMethod.Invoke(plane, null);
        }
        
        // Reset plane's Dead state if it died
        var planeType = plane.GetType();
        var deadProperty = planeType.GetProperty("Dead");
        if (deadProperty != null && (bool)deadProperty.GetValue(plane))
        {
            deadProperty.SetValue(plane, false);
        }
        
        // Re-enable plane after reset
        plane.enabled = true;
    }

    // Observations: Target pos, agent pos, forward, up, velocity, angular velocity
    public override void CollectObservations(VectorSensor sensor)
    {
        Debug.Log("CollectObservations called");
        // Determine target position (single goal or current waypoint)
        Vector3 targetPosition = Vector3.zero;
        if (useWaypointSystem && targetWaypoint != null)
        {
            targetPosition = targetWaypoint.transform.localPosition;
        }
        else if (targetTransform != null)
        {
            targetPosition = targetTransform.localPosition;
        }
        
        // Target position (local)
        sensor.AddObservation(targetPosition);

        // Agent position (local)
        sensor.AddObservation(transform.localPosition);

        // Agent forward vector
        sensor.AddObservation(transform.forward);

        // Agent up vector
        sensor.AddObservation(transform.up);

        // Rigidbody velocity
        sensor.AddObservation(rb.linearVelocity);

        // Rigidbody angular velocity
        sensor.AddObservation(rb.angularVelocity);
        
        // Waypoint progress (always output for consistent observation space)
        // Will be 0 if not using waypoint system
        float waypointProgress = 0f;
        if (useWaypointSystem && totalWaypointCount > 0)
        {
            waypointProgress = (float)waypointsCollected / totalWaypointCount;
        }
        sensor.AddObservation(waypointProgress);
    }

    // Called by AgentISensor to write observations when sensors are stepped (e.g., HeuristicPolicy)
    public void WriteObservations(ObservationWriter writer)
    {
        // Be defensive: Write observations if possible, otherwise write zeros so sensors
        // never cause exceptions during heuristic recording.
        try
        {
            // Determine target position (single goal or current waypoint)
            Vector3 targetPosition = Vector3.zero;
            if (useWaypointSystem && targetWaypoint != null)
            {
                targetPosition = targetWaypoint.transform.localPosition;
            }
            else if (targetTransform != null)
            {
                targetPosition = targetTransform.localPosition;
            }

            Vector3 agentPos = transform != null ? transform.localPosition : Vector3.zero;
            Vector3 forward = transform != null ? transform.forward : Vector3.forward;
            Vector3 up = transform != null ? transform.up : Vector3.up;
            Vector3 linVel = rb != null ? rb.linearVelocity : Vector3.zero;
            Vector3 angVel = rb != null ? rb.angularVelocity : Vector3.zero;

            // Offsets into the writer for each block of observations
            writer.AddList(new float[] { targetPosition.x, targetPosition.y, targetPosition.z }, 0);
            writer.AddList(new float[] { agentPos.x, agentPos.y, agentPos.z }, 3);
            writer.AddList(new float[] { forward.x, forward.y, forward.z }, 6);
            writer.AddList(new float[] { up.x, up.y, up.z }, 9);
            writer.AddList(new float[] { linVel.x, linVel.y, linVel.z }, 12);
            writer.AddList(new float[] { angVel.x, angVel.y, angVel.z }, 15);

            float waypointProgress = 0f;
            if (useWaypointSystem && totalWaypointCount > 0)
            {
                waypointProgress = (float)waypointsCollected / totalWaypointCount;
            }
            writer.AddList(new float[] { waypointProgress }, 18);
        }
        catch (System.Exception e)
        {
            // If anything goes wrong, write zeros to avoid sensor exceptions/padding issues.
            if (debugMode)
            {
                Debug.LogWarning($"WriteObservations failed: {e.Message}");
            }
            // Fill with zeros
            writer.AddList(new float[19], 0);
        }
    }

    // Physics-based actions: pitch, roll, yaw (continuous) - throttle is fixed
    public override void OnActionReceived(ActionBuffers actions)
    {
        // Use speed from inspector (mapped directly to throttle)
        float throttle = droneSpeed;
        
        // Actions: [0] = pitch, [1] = roll, [2] = yaw
        float pitch = Mathf.Clamp(actions.ContinuousActions[0], -1f, 1f);
        float roll = Mathf.Clamp(actions.ContinuousActions[1], -1f, 1f);
        float yaw = Mathf.Clamp(actions.ContinuousActions[2], -1f, 1f);

        // Send control inputs to Plane component (like PlayerController does)
        // Plane.cs expects throttle input as [0, 1] and control input as Vector3(pitch, yaw, roll)
        // Note: PlayerController negates roll input, so we do the same here
        plane.SetThrottleInput(throttle);
        plane.SetControlInput(new Vector3(pitch, yaw, -roll));

        // Check if agent went too far from start (out of bounds)
        float distanceFromStart = Vector3.Distance(transform.localPosition, startPosition);
        if (distanceFromStart > maxDistanceFromStart)
        {
            AddReward(-1.0f);
            EndEpisode();
            return;
        }

        // Reward shaping for better learning
        float reward = 0f;
        
        // Small time penalty to encourage efficiency
        reward += timeStepPenalty;
        
        // Reward for moving toward target (directional alignment)
        // Use correct target based on mode (world positions for consistency)
        Vector3 targetPosition = Vector3.zero;
        bool hasValidTarget = false;
        
        if (useWaypointSystem && targetWaypoint != null)
        {
            targetPosition = targetWaypoint.transform.position; // Use world position for direction calculation
            hasValidTarget = true;
        }
        else if (!useWaypointSystem && targetTransform != null)
        {
            targetPosition = targetTransform.position; // Use world position for direction calculation
            hasValidTarget = true;
        }
        
        if (hasValidTarget)
        {
            Vector3 directionToTarget = (targetPosition - transform.position).normalized;
            Vector3 velocity = rb.linearVelocity;
            if (velocity.magnitude > 0.1f) // Only reward if moving
            {
                float alignment = Vector3.Dot(velocity.normalized, directionToTarget);
                reward += alignment * alignmentRewardMultiplier;
            }
        }
        
        // Reward for maintaining safe altitude
        if (transform.position.y > minSafeAltitude)
        {
            reward += altitudeReward;
        }
        
        // Penalty for excessive G-force (prevents aggressive maneuvers)
        float gForce = plane.LocalGForce.magnitude;
        if (gForce > maxGForce)
        {
            reward += gForcePenalty;
        }
        
        AddReward(reward);

        // Success reward: close to target (only if NOT using waypoint system)
        if (!useWaypointSystem && targetTransform != null)
        {
            float distanceToTarget = Vector3.Distance(transform.position, targetTransform.position);
            if (distanceToTarget < 1.5f)
            {
                AddReward(1.0f);
                EndEpisode();
            }
        }
        
        // Check if all waypoints collected (if using waypoint system)
        if (useWaypointSystem && endEpisodeOnAllWaypoints && totalWaypointCount > 0)
        {
            if (waypointsCollected >= totalWaypointCount)
            {
                AddReward(1.0f); // Bonus for completing all waypoints (scaled for reward consistency)
                if (debugMode)
                {
                    Debug.Log($"All {totalWaypointCount} waypoints collected! Episode complete.");
                }
                EndEpisode();
            }
        }
    }

    // Heuristic: keyboard control mapping using new Input System
    // Pitch: Up/Down arrows (Up = pitch up, Down = pitch down)
    // Roll (Ailerons): Left/Right arrows
    // Yaw (Rudder): Q/E
    // Note: Throttle is fixed via inspector, not controlled by agent
    public override void Heuristic(in ActionBuffers actionsOut)
    {
        var continuous = actionsOut.ContinuousActions;
        var keyboard = Keyboard.current;

        if (keyboard == null)
        {
            // Fallback to legacy Input Manager axes/keys
            float pitchLegacy = Mathf.Clamp(Input.GetAxisRaw("Vertical"), -1f, 1f);
            float rollLegacy = Mathf.Clamp(Input.GetAxisRaw("Horizontal"), -1f, 1f);
            float yawLegacy = 0f;
            if (Input.GetKey(KeyCode.E)) yawLegacy = 1f;
            else if (Input.GetKey(KeyCode.Q)) yawLegacy = -1f;

            continuous[0] = pitchLegacy;
            continuous[1] = rollLegacy;
            continuous[2] = yawLegacy;
            return;
        }

        // Actions: [0] = pitch, [1] = roll, [2] = yaw
        
        // Pitch controlled by Up/Down arrows
        float pitch = 0f;
        if (keyboard.upArrowKey.isPressed) pitch = 1f;
        else if (keyboard.downArrowKey.isPressed) pitch = -1f;
        continuous[0] = pitch;

        // Roll (Ailerons) controlled by Left/Right arrows
        float roll = 0f;
        if (keyboard.rightArrowKey.isPressed) roll = 1f;
        else if (keyboard.leftArrowKey.isPressed) roll = -1f;
        continuous[1] = roll;

        // Yaw (Rudder) controlled by Q/E
        float yaw = 0f;
        if (keyboard.eKey.isPressed) yaw = 1f;
        else if (keyboard.qKey.isPressed) yaw = -1f;
        continuous[2] = yaw;
    }
    
    // Called by WaypointReward when collected
    public void CollectWaypoint(float rewardAmount)
    {
        waypointsCollected++;
        AddReward(rewardAmount);
        if (debugMode)
        {
            Debug.Log($"Waypoint collected! Total: {waypointsCollected}/{totalWaypointCount}, Reward: +{rewardAmount}");
        }
        
        // Find next waypoint
        UpdateTargetWaypoint();
    }
    
    // Find nearest uncollected waypoint
    void UpdateTargetWaypoint()
    {
        targetWaypoint = null;
        float minDistance = float.MaxValue;
        
        if (allWaypoints == null)
        {
            Debug.LogWarning("allWaypoints is null in UpdateTargetWaypoint_1");
            return;
        }
        
        foreach (var waypoint in allWaypoints)
        {
            if (waypoint != null && waypoint.gameObject.activeInHierarchy)
            {
                float distance = Vector3.Distance(transform.position, waypoint.transform.position);
                if (distance < minDistance)
                {
                    minDistance = distance;
                    targetWaypoint = waypoint;
                }
            }
        }
        
        if (debugMode)
        {
            if (targetWaypoint != null)
            {
                Debug.Log($"Target waypoint updated: {targetWaypoint.gameObject.name}, Distance: {minDistance:F1}");
            }
            else
            {
                Debug.Log("No more waypoints available");
            }
        }
    }
    
    // Called by BoundaryWall when hit (optional, for compatibility)
    public void HitBoundary(float penaltyAmount, bool endEpisode)
    {
        AddReward(penaltyAmount);
        if (debugMode)
        {
            Debug.Log($"Boundary hit! Penalty: {penaltyAmount}");
        }
        
        if (endEpisode)
        {
            EndEpisode();
        }
    }

    private void DisableExternalControllers()
    {
        if (playerController != null && playerController.enabled)
        {
            playerController.enabled = false;
            Debug.LogWarning("PlayerController disabled to avoid input conflicts with MoveAgentToGoal");
        }

    }

    // Ensures plane has zero throttle/controls regardless of internal state
    private void ForcePlaneIdleState()
    {
        if (plane == null)
        {
            return;
        }

        // Zero public inputs first
        plane.SetThrottleInput(0f);
        plane.SetControlInput(Vector3.zero);

        // Also clear the Plane's private state so no residual forces remain
        var planeType = plane.GetType();

        var throttleInputField = planeType.GetField("throttleInput", BindingFlags.NonPublic | BindingFlags.Instance);
        throttleInputField?.SetValue(plane, 0f);

        var throttleBackingField = planeType.GetField("<Throttle>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance);
        throttleBackingField?.SetValue(plane, 0f);

        var effectiveInputField = planeType.GetField("<EffectiveInput>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance);
        effectiveInputField?.SetValue(plane, Vector3.zero);

        var controlInputField = planeType.GetField("controlInput", BindingFlags.NonPublic | BindingFlags.Instance);
        controlInputField?.SetValue(plane, Vector3.zero);
    }
}
