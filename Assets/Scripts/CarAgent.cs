using System;
using System.Collections.Generic;
using UnityEngine;

using System;
using System.Collections.Generic;
using UnityEngine;

public class CarAgent : MonoBehaviour
{
    public static readonly List<CarAgent> ActiveCars = new List<CarAgent>();
    [Header("Movement")]
    [SerializeField] float turnSpeed = 120f;
    [SerializeField] float waypointReachDistance = 2.5f;
    [SerializeField] float acceleration = 8f;
    [SerializeField] float deceleration = 14f;
    [SerializeField] float cornerSlowFactor = 0.45f;
    [Header("Zebra & Following")]
    [SerializeField] float stopMarginBeforeZebra = 0.6f;
    [SerializeField] float minFollowGap = 2f;
    [SerializeField] float laneCheckHalfWidth = 1.8f;
    [SerializeField, Range(0.35f, 0.8f)] float commitPastStopFraction = 0.55f;
    [Header("Crash")]
    [SerializeField] float crashRelativeSpeed = 2.2f;
    [SerializeField] float crashImpulseScale = 1.15f;
    [SerializeField] float speedJitter = 1.5f;
    TrafficRoute route;
    TrafficSignalController signalController;
    Rigidbody body;
    float maxSpeed, currentSpeed;
    int currentWaypointIndex = 1;
    bool committedPastCross, crashed, despawnNotified;
    Vector3 approachDirectionXZ;
    Action<CarAgent> onDespawnCallback;
    public float FrontExtent { get; private set; } = 2f;
    public float BackExtent { get; private set; } = 2f;
    public bool Crashed => crashed;

    void Awake() { body = GetComponent<Rigidbody>(); }
    void OnEnable() { if (!ActiveCars.Contains(this)) ActiveCars.Add(this); }
    void OnDisable() { ActiveCars.Remove(this); }

public void Initialize(TrafficRoute assignedRoute, TrafficSignalController signal, float speed, Action<CarAgent> onDespawn)
    {
        route = assignedRoute; signalController = signal; maxSpeed = speed; currentSpeed = speed;
        onDespawnCallback = onDespawn; currentWaypointIndex = 1; committedPastCross = false; crashed = false; despawnNotified = false;
        body = GetComponent<Rigidbody>();
        if (body != null)
        {
            body.isKinematic = false; body.useGravity = false;
            body.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.velocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        }
        CalculateCarExtents();
        if (route != null && route.stopPoint != null && route.waypoints != null && route.waypoints.Length > 0)
        {
            Vector3 dir = route.stopPoint.position - route.waypoints[0].position; dir.y = 0f;
            approachDirectionXZ = dir.sqrMagnitude > 0.001f ? dir.normalized : transform.forward;
        }
        else { approachDirectionXZ = transform.forward; approachDirectionXZ.y = 0f; approachDirectionXZ.Normalize(); }
    }

    void CalculateCarExtents()
    {
        var renderers = GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) { FrontExtent = BackExtent = 2f; return; }
        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
        float front = float.MinValue, back = float.MaxValue;
        for (int x = 0; x <= 1; x++) for (int y = 0; y <= 1; y++) for (int z = 0; z <= 1; z++)
        {
            Vector3 c = new Vector3(x == 0 ? b.min.x : b.max.x, y == 0 ? b.min.y : b.max.y, z == 0 ? b.min.z : b.max.z);
            float localZ = transform.InverseTransformPoint(c).z; front = Mathf.Max(front, localZ); back = Mathf.Min(back, localZ);
        }
        FrontExtent = Mathf.Max(0.5f, front); BackExtent = Mathf.Max(0.5f, -back);
    }

void FixedUpdate()
    {
        if (crashed || route == null || !route.HasValidPath) return;
        if (currentWaypointIndex >= route.waypoints.Length) { Despawn(); return; }
        Transform wp = route.waypoints[currentWaypointIndex];
        Vector3 delta = wp.position - transform.position; delta.y = 0f;
        if (delta.magnitude <= waypointReachDistance)
        {
            currentWaypointIndex++;
            if (currentWaypointIndex >= route.waypoints.Length) { Despawn(); return; }
            wp = route.waypoints[currentWaypointIndex]; delta = wp.position - transform.position; delta.y = 0f;
        }
        if (delta.sqrMagnitude < 0.0001f) return;
        Vector3 desired = delta.normalized;
        float angle = Vector3.Angle(transform.forward, desired);
        float allowed = ComputeAllowedSpeed();
        allowed *= Mathf.Lerp(1f, cornerSlowFactor, Mathf.Clamp01(angle / 60f));
        allowed = Mathf.Clamp(allowed + UnityEngine.Random.Range(-speedJitter, speedJitter), 0f, maxSpeed);
        currentSpeed = Mathf.MoveTowards(currentSpeed, allowed, (allowed > currentSpeed ? acceleration : deceleration) * Time.fixedDeltaTime);
        Quaternion target = Quaternion.LookRotation(desired, Vector3.up);
        Quaternion rotation = Quaternion.RotateTowards(body != null ? body.rotation : transform.rotation, target, turnSpeed * Time.fixedDeltaTime);
        Vector3 forward = rotation * Vector3.forward;
        if (body != null && !body.isKinematic)
        {
            body.MoveRotation(rotation);
            body.velocity = new Vector3(forward.x * currentSpeed, 0f, forward.z * currentSpeed);
        }
        else transform.SetPositionAndRotation(transform.position + forward * currentSpeed * Time.fixedDeltaTime, rotation);
    }

    float SpeedToStopWithin(float distance) => distance <= 0f ? 0f : Mathf.Sqrt(2f * deceleration * distance);

float ComputeAllowedSpeed()
    {
        if (committedPastCross)
            return maxSpeed;

        float target = maxSpeed;
        if (route.stopPoint != null && signalController != null)
        {
            Vector3 toStop = route.stopPoint.position - transform.position; toStop.y = 0f;
            float centerToStop = Vector3.Dot(toStop, approachDirectionXZ);
            float bumperGap = centerToStop - FrontExtent - stopMarginBeforeZebra;
            float crossed = Vector3.Dot(transform.position - route.stopPoint.position, approachDirectionXZ) + FrontExtent;
            if (crossed >= (FrontExtent + BackExtent) * commitPastStopFraction)
            {
                committedPastCross = true;
                return maxSpeed;
            }
            if (!signalController.IsDirectionAllowed(route.originDirection))
                target = Mathf.Min(target, SpeedToStopWithin(bumperGap));
        }

        Vector3 fwd = transform.forward; fwd.y = 0f; if (fwd.sqrMagnitude > 0.0001f) fwd.Normalize();
        Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
        for (int i = 0; i < ActiveCars.Count; i++)
        {
            CarAgent other = ActiveCars[i];
            if (other == null || other == this || other.crashed || Vector3.Dot(fwd, other.transform.forward) < 0.5f) continue;
            Vector3 toOther = other.transform.position - transform.position; toOther.y = 0f;
            float ahead = Vector3.Dot(toOther, fwd);
            if (ahead <= 0f || Mathf.Abs(Vector3.Dot(toOther, right)) > laneCheckHalfWidth) continue;
            float gap = ahead - FrontExtent - other.BackExtent;
            target = Mathf.Min(target, SpeedToStopWithin(gap - minFollowGap));
        }
        return target;
    }

void OnCollisionEnter(Collision collision)
    {
        if (crashed || collision == null) return;
        CarAgent otherCar = collision.gameObject.GetComponentInParent<CarAgent>();
        if (otherCar == null) return;
        float impact = Mathf.Max(collision.relativeVelocity.magnitude, currentSpeed);
        if (impact < crashRelativeSpeed) return;
        crashed = true; currentSpeed = 0f;
        if (body == null) body = GetComponent<Rigidbody>();
        if (body != null)
        {
            body.isKinematic = false; body.useGravity = true; body.constraints = RigidbodyConstraints.None;
            Vector3 contactPoint = collision.contacts.Length > 0 ? collision.GetContact(0).point : transform.position;
            Vector3 normal = collision.contacts.Length > 0 ? collision.GetContact(0).normal : -transform.forward;
            body.AddForceAtPosition(normal * impact * body.mass * crashImpulseScale, contactPoint, ForceMode.Impulse);
        }
        var fx = GetComponent<CarCrashEffects>(); if (fx != null) fx.TriggerCrash(impact);
    }

    public void NotifyCrashDespawn()
    {
        if (despawnNotified) return; despawnNotified = true; ActiveCars.Remove(this); onDespawnCallback?.Invoke(this);
    }

    void Despawn() { NotifyCrashDespawn(); Destroy(gameObject); }
}
