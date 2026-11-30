using UnityEngine;
using Stage = OCDesign.Samurai.SamuraiRailArrival.Stage;

namespace OCDesign.Samurai
{
    [DefaultExecutionOrder(600), DisallowMultipleComponent]
    public sealed class SamuraiRailArrivalCamera : MonoBehaviour
    {
        public const float ReturnSeconds = 1.45f;
        public const float EntranceHold = .45f;
        public const float TowerSeconds = EntranceHold + 4.1f;
        SamuraiRailArrival trip;
        Camera view;
        SamuraiCombatCameraFeedback feedback;
        CanvasGroup combat;
        bool addedGroup, restoreFeedback;
        float ordinaryFov, combatAlpha, lastFov;
        Vector3 lastPosition, cutPosition;
        Quaternion lastRotation, cutRotation;
        float cutFov;
        Stage previous;

        internal void Begin(SamuraiRailArrival arrival)
        {
            trip = arrival;
            view = trip.input.orbitCamera.GetComponent<Camera>();
            feedback = view.GetComponent<SamuraiCombatCameraFeedback>();
            restoreFeedback = feedback && feedback.enabled;
            if (restoreFeedback) feedback.enabled = false;
            ordinaryFov = lastFov = view.fieldOfView;
            lastPosition = view.transform.position;
            lastRotation = view.transform.rotation;
            if (trip.hud && trip.hud.combatRoot)
            {
                addedGroup = !trip.hud.combatRoot.TryGetComponent(out combat);
                if (addedGroup) combat = trip.hud.combatRoot.AddComponent<CanvasGroup>();
                combatAlpha = combat.alpha;
                combat.alpha = 0f;
            }
            previous = Stage.AtStation;
        }

        void LateUpdate()
        {
            if (!trip || !trip.InSequence) return;
            float elapsed = trip.Elapsed;
            if (previous != trip.Phase)
            {
                cutPosition = lastPosition;
                cutRotation = lastRotation;
                cutFov = lastFov;
                previous = trip.Phase;
            }
            Transform car = trip.leadCar;
            Vector3 foot = trip.Player.transform.position;
            Vector3 position, look;
            float lens, blend = 1f;
            Quaternion rotation;
            switch (trip.Phase)
            {
                case Stage.Boarding:
                    position = car.TransformPoint(new Vector3(-3.9f, 1.83f, -2.7f));
                    look = Vector3.Lerp(foot + Vector3.up * 1.1f, car.TransformPoint(new Vector3(-.9f, 1.25f, 0f)), .62f);
                    lens = 55f;
                    blend = Ease(elapsed / .38f);
                    break;
                case Stage.Closing:
                    position = car.TransformPoint(new Vector3(.62f, 1.47f, -1.69f));
                    look = car.TransformPoint(new Vector3(-.59f, 1.52f, .65f));
                    lens = 65f;
                    break;
                case Stage.Riding:
                    float travel = elapsed / trip.timetable.length;
                    if (travel < .20f)
                    {
                        position = car.TransformPoint(new Vector3(.62f, 1.47f, -1.69f));
                        look = car.TransformPoint(new Vector3(-.68f, 1.50f, .72f));
                        lens = 65f;
                    }
                    else if (travel < .71f)
                    {
                        Vector3 skyline = trip.transform.TransformPoint(new Vector3(-22f, 0f, -155f));
                        Vector3 outward = Vector3.ProjectOnPlane(car.position - skyline, Vector3.up).normalized;
                        position = car.position + outward * 18f + Vector3.up * 4.1f + car.forward * 3f;
                        look = Vector3.Lerp(car.position, trip.rollingStock.GetChild(1).position, .70f) + Vector3.up * 1.9f;
                        lens = 45f;
                    }
                    else
                    {
                        position = trip.arrivalCamera.position;
                        look = Vector3.Lerp(car.position, trip.rollingStock.GetChild(1).position, .38f) + Vector3.up * 1.34f;
                        lens = 46f;
                    }
                    break;
                case Stage.Opening:
                    position = cutPosition;
                    look = car.TransformPoint(new Vector3(-.9f, 1.23f, 0f));
                    lens = cutFov;
                    break;
                case Stage.Walking:
                    if (trip.WalkIndex < 4)
                    {
                        position = trip.walkToCourt[3].TransformPoint(new Vector3(-1.7f, 1.80f, 2.2f));
                        look = foot + Vector3.up * 1.08f;
                        lens = 47f;
                    }
                    else
                    {
                        // Raise the sightline on the upper landing to establish the flight still ahead.
                        Vector3 stairFoot = trip.walkToCourt[trip.walkToCourt.Length - 1].position;
                        float approachGate = Ease(1f - Vector3.Distance(foot, stairFoot) / 5f);
                        position = foot + Vector3.Lerp(new Vector3(1f, 1.7f, -3.5f), new Vector3(.90f, 1.56f, -4f), approachGate);
                        look = foot + Vector3.Lerp(new Vector3(0f, 1.26f, .55f), new Vector3(0f, 2.55f, 3.8f), approachGate);
                        lens = 52f;
                    }
                    break;
                case Stage.Tower:
                    // Start with the gate straight ahead, then orbit the shoulder toward the pagoda.
                    Vector3 axis = Vector3.ProjectOnPlane(trip.TowerPoint - foot, Vector3.up).normalized;
                    Vector3 right = Vector3.Cross(Vector3.up, axis);
                    float pan = Ease((elapsed - EntranceHold) / 1.35f);
                    float push = Ease((elapsed - EntranceHold - 1.10f) / 1.65f);
                    Vector3 shoulder = -axis * Mathf.Lerp(2.28f, 2f, push) - right * Mathf.Lerp(.87f, 1.17f, push);
                    Vector3 approach = Vector3.ProjectOnPlane(cutPosition - foot, Vector3.up);
                    position = foot + Vector3.Slerp(approach, shoulder, pan);
                    position.y = Mathf.Lerp(cutPosition.y, foot.y + Mathf.Lerp(1.34f, 2.72f, push), pan);
                    rotation = Quaternion.LookRotation(trip.TowerPoint - position, Vector3.up)
                        * Quaternion.Euler(Mathf.Lerp(5.5f, 0f, push), Mathf.Lerp(4f, 0f, push), 0f);
                    lens = Mathf.Lerp(Mathf.Lerp(cutFov, 40f, pan), 17f, push);
                    Apply(position, Quaternion.Slerp(cutRotation, rotation, pan), lens);
                    return;
                default:
                    var orbit = trip.input.orbitCamera;
                    float turnBack = Ease((elapsed - .12f) / (ReturnSeconds - .12f));
                    Apply(Vector3.Lerp(cutPosition, orbit.UnshakenPosition, turnBack),
                        Quaternion.Slerp(cutRotation, orbit.UnshakenRotation, turnBack),
                        Mathf.Lerp(cutFov, ordinaryFov, Ease(elapsed / .95f)));
                    return;
            }
            rotation = Quaternion.LookRotation(look - position, Vector3.up);
            Apply(Vector3.Lerp(cutPosition, position, blend), Quaternion.Slerp(cutRotation, rotation, blend),
                Mathf.Lerp(cutFov, lens, blend));
        }

        void Apply(Vector3 position, Quaternion rotation, float lens)
        {
            view.transform.SetPositionAndRotation(position, rotation);
            view.fieldOfView = lastFov = lens;
            lastPosition = position;
            lastRotation = rotation;
        }

        static float Ease(float t) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));

        internal void End()
        {
            if (!trip) return;
            view.fieldOfView = ordinaryFov;
            var orbit = trip.input.orbitCamera;
            view.transform.SetPositionAndRotation(orbit.UnshakenPosition, orbit.UnshakenRotation);
            if (restoreFeedback && feedback) feedback.enabled = true;
            if (combat)
            {
                combat.alpha = combatAlpha;
                if (addedGroup) Destroy(combat);
            }
            combat = null;
            trip = null;
        }
    }
}
