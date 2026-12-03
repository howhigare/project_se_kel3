using UnityEngine;

public class TrafficRoute : MonoBehaviour
{
    [Header("Route Identity")]
    public TrafficDirection originDirection;
    public TrafficDirection destinationDirection;

    [Header("Zebra Cross Stop Line")]
    public Transform stopPoint;

    [Header("Ordered Waypoints (Spawn -> Exit)")]
    public Transform[] waypoints;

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
