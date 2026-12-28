using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Prophetie.AssetViewer
{
    /// <summary>
    /// Two-handed grab for the inspected asset. One hand moves and rotates it.
    /// Two hands rotate around the pivot between the controllers and scale by
    /// the change in hand distance, snapping to exact 1:1 meter scale.
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable))]
    public sealed class TwoHandedAssetManipulator : MonoBehaviour
    {
        [SerializeField] AssetViewerConfig config;
        [SerializeField] TurntableRig turntable;
        [SerializeField] Transform scaleTarget;

        XRGrabInteractable grab;
        readonly List<IXRSelectInteractor> hands = new List<IXRSelectInteractor>(2);

        Vector3 oneHandLocalOffset;
        Quaternion oneHandRotationOffset;
        bool oneHandCaptured;

        float twoHandStartDistance;
        float twoHandStartScale;
        Vector3 twoHandStartDirection;
        Quaternion twoHandStartRotation;
        Vector3 twoHandStartMidpoint;
        Vector3 twoHandStartPosition;
        bool twoHandCaptured;
        bool snappedToTrueScale;

        public float CurrentScale
        {
            get
            {
                Transform target = ScaleTarget;
                return target.localScale.x;
            }
        }

        Transform ScaleTarget => scaleTarget != null ? scaleTarget : transform;

        public void Configure(AssetViewerConfig viewerConfig, TurntableRig rig, Transform target)
        {
            config = viewerConfig;
            turntable = rig;
            scaleTarget = target;
        }

        void Awake()
        {
            grab = GetComponent<XRGrabInteractable>();
            grab.selectMode = InteractableSelectMode.Multiple;
            grab.trackPosition = false;
            grab.trackRotation = false;
            grab.throwOnDetach = false;
            if (scaleTarget == null)
                scaleTarget = transform;
        }

        void OnEnable()
        {
            grab.selectEntered.AddListener(OnSelectEntered);
            grab.selectExited.AddListener(OnSelectExited);
        }

        void OnDisable()
        {
            grab.selectEntered.RemoveListener(OnSelectEntered);
            grab.selectExited.RemoveListener(OnSelectExited);
        }

        void OnSelectEntered(SelectEnterEventArgs args)
        {
            if (!hands.Contains(args.interactorObject))
                hands.Add(args.interactorObject);
            oneHandCaptured = false;
            twoHandCaptured = false;
            if (turntable != null)
                turntable.SetPausedByGrab(true);
        }

        void OnSelectExited(SelectExitEventArgs args)
        {
            hands.Remove(args.interactorObject);
            oneHandCaptured = false;
            twoHandCaptured = false;
            if (hands.Count == 0 && turntable != null)
                turntable.SetPausedByGrab(false);
        }

        Transform leftController;
        Transform rightController;
        bool leftGrip;
        bool rightGrip;
        readonly List<Transform> deviceHands = new List<Transform>(2);

        void LateUpdate()
        {
            PruneHands();
            if (hands.Count == 0)
                ReadGripFallback();

            int count = hands.Count > 0 ? hands.Count : deviceHands.Count;
            if (count >= 2)
                UpdateTwoHands();
            else if (count == 1)
                UpdateOneHand();
            else
            {
                oneHandCaptured = false;
                twoHandCaptured = false;
                if (turntable != null)
                    turntable.SetPausedByGrab(false);
            }
        }

        void ReadGripFallback()
        {
            deviceHands.Clear();
            if (leftController == null)
            {
                GameObject left = GameObject.Find("Left Controller");
                if (left != null)
                    leftController = left.transform;
            }
            if (rightController == null)
            {
                GameObject right = GameObject.Find("Right Controller");
                if (right != null)
                    rightController = right.transform;
            }

            bool leftNow = GripHeld(XRNode.LeftHand);
            bool rightNow = GripHeld(XRNode.RightHand);
            if (leftNow && leftController != null)
                deviceHands.Add(leftController);
            if (rightNow && rightController != null)
                deviceHands.Add(rightController);

            if ((leftNow && !leftGrip) || (rightNow && !rightGrip))
            {
                oneHandCaptured = false;
                twoHandCaptured = false;
            }
            leftGrip = leftNow;
            rightGrip = rightNow;
            if (deviceHands.Count > 0 && turntable != null)
                turntable.SetPausedByGrab(true);
        }

        static bool GripHeld(XRNode node)
        {
            InputDevice device = InputDevices.GetDeviceAtXRNode(node);
            if (!device.isValid)
                return false;
            if (device.TryGetFeatureValue(CommonUsages.gripButton, out bool pressed) && pressed)
                return true;
            return device.TryGetFeatureValue(CommonUsages.grip, out float amount) && amount > 0.7f;
        }

        Transform HandTransform(int index)
        {
            if (hands.Count > 0)
                return hands[index].GetAttachTransform(grab);
            return deviceHands[index];
        }

        void PruneHands()
        {
            for (int i = hands.Count - 1; i >= 0; i--)
            {
                if (hands[i] == null)
                    hands.RemoveAt(i);
            }
        }

        void UpdateOneHand()
        {
            Transform hand = HandTransform(0);
            if (hand == null)
                return;

            Transform target = ScaleTarget;
            if (!oneHandCaptured)
            {
                oneHandLocalOffset = Quaternion.Inverse(hand.rotation) * (target.position - hand.position);
                oneHandRotationOffset = Quaternion.Inverse(hand.rotation) * target.rotation;
                oneHandCaptured = true;
                twoHandCaptured = false;
                return;
            }

            target.SetPositionAndRotation(
                hand.position + hand.rotation * oneHandLocalOffset,
                hand.rotation * oneHandRotationOffset);
        }

        void UpdateTwoHands()
        {
            Transform a = HandTransform(0);
            Transform b = HandTransform(1);
            if (a == null || b == null)
                return;

            Transform target = ScaleTarget;
            Vector3 midpoint = (a.position + b.position) * 0.5f;
            Vector3 direction = b.position - a.position;
            float distance = direction.magnitude;
            if (distance < 0.001f)
                return;

            if (!twoHandCaptured)
            {
                twoHandStartDistance = distance;
                twoHandStartScale = target.localScale.x;
                twoHandStartDirection = direction.normalized;
                twoHandStartRotation = target.rotation;
                twoHandStartMidpoint = midpoint;
                twoHandStartPosition = target.position;
                twoHandCaptured = true;
                oneHandCaptured = false;
                snappedToTrueScale = Mathf.Approximately(twoHandStartScale, 1f);
                return;
            }

            float ratio = distance / twoHandStartDistance;
            float desired = twoHandStartScale * ratio;
            float snapped = config != null ? config.SnapToTrueScale(desired) : desired;
            bool nowSnapped = Mathf.Approximately(snapped, 1f);
            if (nowSnapped && !snappedToTrueScale)
                PulseHaptics(0.45f, 0.04f);
            snappedToTrueScale = nowSnapped;

            float scale = config != null ? config.ClampScale(snapped) : Mathf.Max(0.01f, snapped);
            target.localScale = Vector3.one * scale;

            Quaternion swing = Quaternion.FromToRotation(twoHandStartDirection, direction.normalized);
            Quaternion rotation = swing * twoHandStartRotation;
            Vector3 pivotOffset = twoHandStartPosition - twoHandStartMidpoint;
            Vector3 position = midpoint + swing * (pivotOffset * (scale / Mathf.Max(0.0001f, twoHandStartScale)));
            target.SetPositionAndRotation(position, rotation);
        }

        public void ApplyScalePreset(float preset)
        {
            float scale = config != null ? config.ClampScale(preset) : Mathf.Max(0.01f, preset);
            ScaleTarget.localScale = Vector3.one * scale;
            if (Mathf.Approximately(scale, 1f))
                PulseHaptics(0.35f, 0.03f);
            twoHandCaptured = false;
            oneHandCaptured = false;
        }

        public void ResetToTrueScale()
        {
            ApplyScalePreset(1f);
        }

        void PulseHaptics(float amplitude, float duration)
        {
            SendHaptic(XRNode.LeftHand, amplitude, duration);
            SendHaptic(XRNode.RightHand, amplitude, duration);
        }

        static void SendHaptic(XRNode node, float amplitude, float duration)
        {
            InputDevice device = InputDevices.GetDeviceAtXRNode(node);
            if (device.isValid)
                device.SendHapticImpulse(0u, amplitude, duration);
        }
    }
}
