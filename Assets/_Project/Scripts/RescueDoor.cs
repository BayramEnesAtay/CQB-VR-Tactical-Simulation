using System;
using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[RequireComponent(typeof(Rigidbody))]
public sealed class RescueDoor : MonoBehaviour
{
    public static Func<RescueDoor, bool> ToggleInterceptor;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        ToggleInterceptor = null;
    }

    public float openAngle = 90f;
    public float seconds = 0.65f;
    public XRSimpleInteractable handle;
    public BoxCollider leaf;

    public event Action<bool> SwingStarted;
    public event Action<bool> SwingCompleted;
    public event Action<bool> SwingBlocked;

    public bool IsOpen => _isOpen;
    public bool IsSwinging => _anim != null;

    readonly Collider[] _hits = new Collider[16];
    Quaternion _closed;
    bool _closedInitialized;
    Coroutine _anim;
    float _angle;
    bool _isOpen;

    void Awake()
    {
        var rb = GetComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        EnsureClosedInitialized();
    }

    void EnsureClosedInitialized()
    {
        if (_closedInitialized) return;
        _closed = transform.localRotation;
        _closedInitialized = true;
    }

    void OnEnable() { if (handle) handle.selectEntered.AddListener(OnSelect); }
    void OnDisable()
    {
        if (handle) handle.selectEntered.RemoveListener(OnSelect);
        if (_anim != null) { StopCoroutine(_anim); _anim = null; }
    }

    void OnSelect(SelectEnterEventArgs _)
    {
        if (!CQB.Rescue.Coop.RescueCoopPlayer.LocalDowned) Toggle();
    }

    public void Toggle()
    {
        if (ToggleInterceptor != null && ToggleInterceptor(this)) return;
        if (_anim != null || !isActiveAndEnabled || Mathf.Approximately(openAngle, 0f)) return;
        EnsureClosedInitialized();
        _anim = StartCoroutine(Swing(_isOpen ? 0f : openAngle));
    }

    public void ApplyNetworkOpen(bool targetOpen, bool instant = false)
    {
        EnsureClosedInitialized();
        float targetAngle = targetOpen ? openAngle : 0f;
        if (instant)
        {
            if (_anim != null) { StopCoroutine(_anim); _anim = null; }
            _isOpen = targetOpen;
            _angle = targetAngle;
            transform.localRotation = _closed * Quaternion.Euler(0f, _angle, 0f);
            return;
        }

        if (_anim != null) { StopCoroutine(_anim); _anim = null; }
        if (_isOpen == targetOpen && Mathf.Approximately(_angle, targetAngle)) return;
        if (!isActiveAndEnabled || Mathf.Approximately(openAngle, 0f) || Mathf.Approximately(_angle, targetAngle))
        {
            _isOpen = targetOpen;
            _angle = targetAngle;
            transform.localRotation = _closed * Quaternion.Euler(0f, _angle, 0f);
            return;
        }

        _anim = StartCoroutine(Swing(targetAngle, checkOverlap: false));
    }

    public void ApplyNetworkBlocked(bool revertToOpen)
    {
        EnsureClosedInitialized();
        if (_anim != null) { StopCoroutine(_anim); _anim = null; }
        SwingBlocked?.Invoke(!revertToOpen);
        float targetAngle = revertToOpen ? openAngle : 0f;
        if (!isActiveAndEnabled || Mathf.Approximately(_angle, targetAngle))
        {
            _angle = targetAngle;
            _isOpen = revertToOpen;
            transform.localRotation = _closed * Quaternion.Euler(0f, _angle, 0f);
            return;
        }

        _anim = StartCoroutine(ReturnAfterBlocked(targetAngle, revertToOpen));
    }

    IEnumerator Swing(float target, bool checkOverlap = true)
    {
        float origin = _angle;
        float speed = Mathf.Abs(openAngle) / Mathf.Max(0.01f, seconds);
        bool targetIsOpen = !Mathf.Approximately(target, 0f);
        bool opening = targetIsOpen;
        bool reversing = false;
        bool moved = false;
        while (!Mathf.Approximately(_angle, target))
        {
            float next = Mathf.MoveTowards(_angle, target, Mathf.Min(4f, speed * Time.deltaTime));
            Quaternion nextLocal = _closed * Quaternion.Euler(0f, next, 0f);
            if (checkOverlap && OverlapsPlayer(nextLocal))
            {
                if (reversing) break;
                reversing = true;
                target = origin;
                if (moved) SwingBlocked?.Invoke(opening);
                yield return null;
                continue;
            }
            if (!moved)
            {
                moved = true;
                SwingStarted?.Invoke(opening);
            }
            _angle = next;
            transform.localRotation = nextLocal;
            yield return null;
        }
        _anim = null;
        if (!reversing && moved)
        {
            _isOpen = targetIsOpen;
            SwingCompleted?.Invoke(opening);
        }
    }

    IEnumerator ReturnAfterBlocked(float target, bool revertToOpen)
    {
        float speed = Mathf.Abs(openAngle) / Mathf.Max(0.01f, seconds);
        while (!Mathf.Approximately(_angle, target))
        {
            _angle = Mathf.MoveTowards(_angle, target, Mathf.Min(4f, speed * Time.deltaTime));
            transform.localRotation = _closed * Quaternion.Euler(0f, _angle, 0f);
            yield return null;
        }
        _anim = null;
        _isOpen = revertToOpen;
    }

    bool OverlapsPlayer(Quaternion nextLocal)
    {
        if (!leaf) return false;
        Quaternion nextRoot = transform.parent ? transform.parent.rotation * nextLocal : nextLocal;
        Quaternion delta = nextRoot * Quaternion.Inverse(transform.rotation);
        Vector3 c = transform.position + delta * (leaf.transform.TransformPoint(leaf.center) - transform.position);
        Vector3 h = Vector3.Scale(leaf.size, leaf.transform.lossyScale) * 0.5f;
        h = new(Mathf.Abs(h.x), Mathf.Abs(h.y), Mathf.Abs(h.z));
        int n = Physics.OverlapBoxNonAlloc(c, h, _hits, delta * leaf.transform.rotation, ~0, QueryTriggerInteraction.Ignore);
        if (n == _hits.Length) return true;
        for (int i = 0; i < n; i++)
        {
            if (_hits[i] is CharacterController ||
                _hits[i].GetComponentInParent<CQB.Rescue.HostageDecision>() != null ||
                _hits[i].GetComponentInParent<CQB.Rescue.Coop.RemotePlayerProxy>() != null) return true;
        }
        return false;
    }
}
