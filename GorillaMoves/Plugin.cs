using BepInEx;
using UnityEngine;
using Photon.Pun;
using Photon.Realtime;
using ExitGames.Client.Photon;
using System.Collections.Generic;

namespace GorillaMoves;

[BepInPlugin("com.pico.gorillamoves", "GorillaMoves", "1.0.0")]
public class GorillaMoves : BaseUnityPlugin, IOnEventCallback
{
    // player
    private Transform _body;
    private float _currentAngle;
    private float _prevAppliedAngle;
    private int _findAttempts;

    // other "remote" players
    private sealed class RemotePlayer
    {
        public Transform Body;
        public float TargetAngle;
        public float CurrentAngle;
    }
    private readonly Dictionary<int, RemotePlayer> _remotePlayers = new();

    private const byte BodyAngleEventCode = 0xBE;
    private const float SendThreshold = 0.5f;
    private float _lastSentAngle = float.NaN;

    const float MaxAngle = 90f;
    const float Deadzone = 0.1f;
    const float SmoothSpeed = 10f;

    void OnEnable()
    {
        Application.onBeforeRender += OnBeforeRender;
        PhotonNetwork.AddCallbackTarget(this);
    }

    void OnDisable()
    {
        Application.onBeforeRender -= OnBeforeRender;
        PhotonNetwork.RemoveCallbackTarget(this);
    }

    void Update()
    {
        if (_body == null) { TryFind(); return; }

        float joystickY = ControllerInputPoller.instance.rightControllerPrimary2DAxis.y;
        if (Mathf.Abs(joystickY) < Deadzone) joystickY = 0f;

        _currentAngle = Mathf.Lerp(_currentAngle, -joystickY * MaxAngle, Time.deltaTime * SmoothSpeed);

        if (PhotonNetwork.InRoom && (float.IsNaN(_lastSentAngle) || Mathf.Abs(_currentAngle - _lastSentAngle) > SendThreshold))
        {
            PhotonNetwork.RaiseEvent(
                BodyAngleEventCode,
                new object[] { _currentAngle },
                new RaiseEventOptions { Receivers = ReceiverGroup.Others },
                SendOptions.SendUnreliable);
            _lastSentAngle = _currentAngle;
        }

        foreach (var kv in _remotePlayers)
        {
            var remote = kv.Value;
            remote.CurrentAngle = Mathf.Lerp(remote.CurrentAngle, remote.TargetAngle, Time.deltaTime * SmoothSpeed);

            // try find ur BOOODYYY till it find
            if (remote.Body == null)
                remote.Body = FindRemoteBody(kv.Key);
        }
    }

    // runs before late update
    [BeforeRenderOrder(int.MaxValue)]
    void OnBeforeRender()
    {
        // local
        if (_body != null)
        {
            float delta = _currentAngle - _prevAppliedAngle;
            _prevAppliedAngle = _currentAngle;
            if (!Mathf.Approximately(delta, 0f))
            {
                Vector3 pivot = _body.position + _body.up * 0.4f;
                _body.RotateAround(pivot, _body.right, delta);
            }
        }

        // "remote"
        foreach (var remote in _remotePlayers.Values)
        {
            if (remote.Body == null) continue;
            float angle = remote.CurrentAngle;
            if (Mathf.Approximately(angle, 0f)) continue;
            Vector3 pivot = remote.Body.position + remote.Body.up * 0.4f;
            remote.Body.RotateAround(pivot, remote.Body.right, angle);
        }
    }

    public void OnEvent(EventData photonEvent)
    {
        if (photonEvent.Code != BodyAngleEventCode) return;

        int actor = photonEvent.Sender;
        float angle = (float)((object[])photonEvent.CustomData)[0];

        if (!_remotePlayers.TryGetValue(actor, out RemotePlayer remote))
        {
            remote = new RemotePlayer();
            _remotePlayers[actor] = remote;
        }
        remote.TargetAngle = angle;
    }

    Transform FindRemoteBody(int actorNumber)
    {
        // search vrrig
        foreach (var rig in FindObjectsOfType<VRRig>())
        {
            var pv = rig.GetComponent<PhotonView>();
            if (pv == null || pv.IsMine || pv.Owner?.ActorNumber != actorNumber) continue;

            Transform body = rig.transform.Find("rig/body_pivot/body")
                          ?? rig.transform.Find("RigBody/rig/body_pivot/body");
            if (body != null)
            {
                Logger.LogInfo($"[GorillaMoves] Found da remote body for {actorNumber} from da vr rig");
                return body;
            }

            foreach (Transform t in rig.GetComponentsInChildren<Transform>(true))
                if (t.name == "body")
                {
                    Logger.LogInfo($"[GorillaMoves] found da remote body for {actorNumber} from da name search");
                    return t;
                }
        }

        return null;
    }

    void TryFind()
    {
        _findAttempts++;

        var localGorillaPlayer = GameObject.Find("Local Gorilla Player")?.transform;
        if (localGorillaPlayer == null)
        {
            if (_findAttempts % 60 == 0)
                Logger.LogWarning($"[GorillaMoves] 'ur oo oo aa body' is lost (been looking for it for this amount: {_findAttempts})");
            return;
        }

        Transform body = localGorillaPlayer.Find("rig")?.Find("body_pivot")?.Find("body");
        if (body == null)
        {
            if (_findAttempts % 60 == 0)
                Logger.LogWarning("[GorillaMoves] where is ur body");
            return;
        }

        _body = body;
        Logger.LogInfo($"[GorillaMoves] found ur body twin — local brainrot: {body.localEulerAngles}");
    }
}
