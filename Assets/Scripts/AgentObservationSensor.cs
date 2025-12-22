using UnityEngine;
using Unity.MLAgents.Sensors;

// SensorComponent that exposes the Agent's CollectObservations() data to the sensor stack
public class AgentObservationSensor : SensorComponent
{
    [HideInInspector]
    public MoveAgentToGoal agent;

    [SerializeField]
    int m_ObservationSize = 19;

    [SerializeField]
    string m_SensorName = "AgentVectorSensor";

    // Newer ML-Agents versions expect CreateSensors() to return an array of ISensor
    public override ISensor[] CreateSensors()
    {
        if (agent == null)
        {
            agent = GetComponent<MoveAgentToGoal>();
        }
        return new ISensor[] { new AgentISensor(agent, m_ObservationSize, m_SensorName) };
    }

    // Helper to set agent at runtime
    public void SetAgent(MoveAgentToGoal a)
    {
        agent = a;
    }
}

class AgentISensor : ISensor
{
    MoveAgentToGoal m_Agent;
    int m_Size;
    string m_Name;

    public AgentISensor(MoveAgentToGoal agent, int size, string name)
    {
        m_Agent = agent;
        m_Size = size;
        m_Name = name;
    }

    public ObservationSpec GetObservationSpec() => ObservationSpec.Vector(m_Size);

    public int Write(ObservationWriter writer)
    {
        if (m_Agent != null)
        {
            m_Agent.WriteObservations(writer);
            return m_Size;
        }
        return 0;
    }

    public byte[] GetCompressedObservation() => null;
    public void Update() { }
    public void Reset() { }
    public string GetName() => m_Name;
    public SensorCompressionType GetCompressionType() => SensorCompressionType.None;
    public CompressionSpec GetCompressionSpec() => CompressionSpec.Default();
    
    public BuiltInSensorType GetBuiltInSensorType() => BuiltInSensorType.VectorSensor;
}
