using UnityEngine;

public class TrafficRoute : MonoBehaviour
{
    [Header("Route Identity")]
    public TrafficDirection originDirection;
    public TrafficDirection destinationDirection;

    [Header("Zebra Cross Stop Line")]
    
    [Tooltip("Opsional. Garis zebra cross tujuan yang harus dilewati sebelum collider mobil dimatikan.")]
    public Transform destinationCrossingPoint;
    [Tooltip("Arah dari zebra cross tujuan ke luar jalan.")]
    public Vector3 destinationExitDirection = Vector3.zero;
public Transform stopPoint;

    [Header("Ordered Waypoints (Spawn -> Exit)")]
    public Transform[] waypoints;

    
    public Vector3 GetDestinationExitDirection()
    {
        if (destinationExitDirection.sqrMagnitude > 0.001f)
            return destinationExitDirection.normalized;
        if (waypoints != null && waypoints.Length >= 2 && waypoints[waypoints.Length - 1] != null && waypoints[waypoints.Length - 2] != null)
        {
            Vector3 direction = waypoints[waypoints.Length - 1].position - waypoints[waypoints.Length - 2].position;
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.001f) return direction.normalized;
        }
        return Vector3.zero;
    }
public bool HasValidPath => waypoints != null && waypoints.Length >= 2;

    private void OnDrawGizmos()
    {
        if (waypoints == null || waypoints.Length < 2)
            return;

        Gizmos.color = Color.cyan;
        for (int i = 0; i < waypoints.Length - 1; i++)
        {
            if (waypoints[i] != null && waypoints[i + 1] != null)
            {
                Gizmos.DrawLine(waypoints[i].position, waypoints[i + 1].position);
                Gizmos.DrawSphere(waypoints[i].position, 0.4f);
            }
        }

        if (waypoints[waypoints.Length - 1] != null)
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawSphere(waypoints[waypoints.Length - 1].position, 0.5f);
        }

        if (stopPoint != null)
        {
            Gizmos.color = Color.red;
            Gizmos.DrawSphere(stopPoint.position, 0.5f);
        }
    }
}
