using UnityEngine;

public class TrafficSignalController : MonoBehaviour
{
    [Header("Initial State")]
    [SerializeField] private bool startAllAllowed = true;

    [Header("Controls")]
    [SerializeField] private KeyCode stopAllKey = KeyCode.S;
    [SerializeField] private KeyCode allowSouthKey = KeyCode.W;
    [SerializeField] private KeyCode allowEastKey = KeyCode.A;
    [SerializeField] private KeyCode allowWestKey = KeyCode.D;

    private bool southAllowed;
    private bool eastAllowed;
    private bool westAllowed;

    public bool SouthAllowed => southAllowed;
    public bool EastAllowed => eastAllowed;
    public bool WestAllowed => westAllowed;

    private void Awake()
    {
        southAllowed = startAllAllowed;
        eastAllowed = startAllAllowed;
        westAllowed = startAllAllowed;
    }

    private void Update()
    {
        if (Input.GetKeyDown(stopAllKey))
        {
            southAllowed = false;
            eastAllowed = false;
            westAllowed = false;
        }

        if (Input.GetKeyDown(allowSouthKey))
        {
            southAllowed = true;
        }

        if (Input.GetKeyDown(allowEastKey))
        {
            eastAllowed = true;
        }

        if (Input.GetKeyDown(allowWestKey))
        {
            westAllowed = true;
        }
    }

    public bool IsDirectionAllowed(TrafficDirection direction)
    {
        switch (direction)
        {
            case TrafficDirection.South:
                return southAllowed;
            case TrafficDirection.East:
                return eastAllowed;
            case TrafficDirection.West:
                return westAllowed;
            default:
                return true;
        }
    }
}
