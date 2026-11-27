using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OCDesign.Samurai
{
    [DefaultExecutionOrder(-40), DisallowMultipleComponent]
    public sealed class SamuraiRailArrival : MonoBehaviour
    {
        public enum Stage { Inactive, AtStation, Boarding, Closing, Riding, Opening, Walking, Tower, Handoff, Complete }

        [Header("车站与线路")]
        public Transform departure, rollingStock, leadCar, doorForward, doorAft, arrivalCamera;
        public BoxCollider doorway;
        public AnimationClip timetable;
        public Transform[] walkToCourt;
        public Canvas boardPrompt;
        [Header("庭院场景")]
        public SamuraiPlayerInput input;
        public SamuraiCourtyardCheckpoint checkpoint;
        public SamuraiHUDView hud;
        public Transform tower;
        public GameObject cityTraffic;

        public Stage Phase { get; private set; }
        public float Elapsed { get; private set; }
        public int WalkIndex { get; private set; }
        // The pagoda pivot is at the foot of its stone base.
        public Vector3 TowerPoint => tower.TransformPoint(new Vector3(0f, 9.5f, 0f));
        public bool InSequence => Phase >= Stage.Boarding && Phase <= Stage.Handoff;
        public SamuraiCombatant Player => input.actor;

        const float Floor = .48f, SlideSeconds = .78f, DoorTravel = .73f;
        SamuraiRailArrivalCamera shots;
        SamuraiInputFrame command;
        Vector3 forwardClosed, aftClosed;
        bool carrying, motorWasEnabled, wasRunningCityTrain, changedTraffic, ready;
        bool atThreshold;
        float stalled;
        Vector3 lastFoot;

        IEnumerator Start()
        {
            if (!input || !input.actor || !input.orbitCamera || !tower || !timetable || !departure ||
                !rollingStock || !leadCar || !doorForward || !doorAft || !doorway || !arrivalCamera ||
                walkToCourt == null || walkToCourt.Length == 0 || !TryGetComponent(out shots)) yield break;
            forwardClosed = leadCar.InverseTransformPoint(doorForward.position);
            aftClosed = leadCar.InverseTransformPoint(doorAft.position);
            ready = true;
            // The shrine restores a validated save one frame after Start.
            if (checkpoint && PlayerPrefs.HasKey(checkpoint.persistenceKey))
            {
                yield return null;
                yield return null;
            }
            if (checkpoint && checkpoint.HasSavedCheckpoint)
            {
                SampleTrain(timetable.length);
                SetDoors(1f);
                Enter(Stage.Complete);
                yield break;
            }
            SampleTrain(0f);
            SetDoors(0f);
            wasRunningCityTrain = cityTraffic && cityTraffic.activeSelf;
            if (wasRunningCityTrain) { cityTraffic.SetActive(false); changedTraffic = true; }
            PlacePlayer(departure.position, departure.rotation, true);
            input.orbitCamera.ResetView();
            Player.CombatReset += OnReset;
            Enter(Stage.AtStation);
        }

        void Enter(Stage next)
        {
            Phase = next;
            Elapsed = stalled = 0f;
            command = default;
            lastFoot = Player.transform.position;
        }

        bool CanBoard()
        {
            if (Phase != Stage.AtStation || !input.HasCursorCapture || Time.timeScale <= 0f ||
                !Player.CanAct || Player.IsDead || Player.IsGuarding || Player.IsHitStopped) return false;
            Vector3 p = leadCar.InverseTransformPoint(Player.transform.position);
            return p.x < -.96f && p.x >= -4.05f && Mathf.Abs(p.z) < 2.25f && Mathf.Abs(p.y - Floor) < .55f;
        }

        public bool TryBoard()
        {
            if (!CanBoard()) return false;
            if (boardPrompt) boardPrompt.enabled = false;
            shots.Begin(this);
            input.SetSceneInput(ReadSceneInput);
            atThreshold = false;
            Enter(Stage.Boarding);
            return true;
        }

        SamuraiInputFrame ReadSceneInput() => command;

        void Update()
        {
            if (Phase == Stage.AtStation)
            {
                bool board = CanBoard();
                if (boardPrompt) boardPrompt.enabled = board;
                if (board && Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame) TryBoard();
                return;
            }
            if (!InSequence || Time.deltaTime <= 0f) return;
            Elapsed += Time.deltaTime;
            command = default;
            switch (Phase)
            {
                case Stage.Boarding:
                    SetDoors(Elapsed / SlideSeconds);
                    if (Elapsed < SlideSeconds) break;
                    if (!atThreshold)
                    {
                        atThreshold = WalkTowards(leadCar.TransformPoint(new Vector3(-1.4f, Floor, 0f)));
                        break;
                    }
                    if (WalkTowards(leadCar.TransformPoint(new Vector3(.02f, Floor, 0f))))
                    {
                        carrying = true;
                        motorWasEnabled = Player.Motor.enabled;
                        Player.Motor.enabled = false;
                        HoldPassenger();
                        Enter(Stage.Closing);
                    }
                    break;
                case Stage.Closing:
                    SetDoors(1f - Elapsed / SlideSeconds);
                    if (Elapsed >= SlideSeconds) Enter(Stage.Riding);
                    break;
                case Stage.Riding:
                    SampleTrain(Mathf.Min(Elapsed, timetable.length));
                    HoldPassenger();
                    if (Elapsed >= timetable.length) Enter(Stage.Opening);
                    break;
                case Stage.Opening:
                    SetDoors(Elapsed / SlideSeconds);
                    if (Elapsed >= SlideSeconds + .18f)
                    {
                        ReleasePassenger();
                        WalkIndex = 0;
                        Enter(Stage.Walking);
                        RestoreTraffic();
                    }
                    break;
                case Stage.Walking:
                    if (WalkTowards(walkToCourt[WalkIndex].position) && ++WalkIndex == walkToCourt.Length)
                        Enter(Stage.Tower);
                    break;
                case Stage.Tower:
                    if (Elapsed >= SamuraiRailArrivalCamera.EntranceHold)
                        Player.FaceDirection(TowerPoint - Player.transform.position, Time.deltaTime);
                    if (Elapsed >= SamuraiRailArrivalCamera.TowerSeconds)
                    {
                        Transform landing = walkToCourt[walkToCourt.Length - 1];
                        input.orbitCamera.ResetView(landing.eulerAngles.y, -6f);
                        Enter(Stage.Handoff);
                    }
                    break;
                case Stage.Handoff:
                    Player.FaceDirection(walkToCourt[walkToCourt.Length - 1].forward, Time.deltaTime);
                    if (Elapsed >= SamuraiRailArrivalCamera.ReturnSeconds) Finish();
                    break;
            }
        }

        bool WalkTowards(Vector3 point)
        {
            Vector3 offset = Vector3.ProjectOnPlane(point - Player.transform.position, Vector3.up);
            float distance = offset.magnitude;
            if (distance < .13f)
            {
                stalled = 0f;
                return true;
            }
            Vector3 direction = offset / distance;
            float amount = Mathf.Min(1f, distance / Mathf.Max(.01f, Player.Profile.walkSpeed * Time.deltaTime));
            command.move = Vector2.up * amount;
            command.moveWorld = direction * amount;
            if ((Player.transform.position - lastFoot).sqrMagnitude > .0025f)
            {
                stalled = 0f;
                lastFoot = Player.transform.position;
            }
            else if ((stalled += Time.deltaTime) > 2f)
            {
                // A moved prop or an interrupted actor must not leave gameplay locked.
                if (Phase == Stage.Boarding) ReturnToStation();
                else RecoverAtCourt();
            }
            return false;
        }

        void HoldPassenger()
        {
            var forward = Vector3.ProjectOnPlane(leadCar.forward, Vector3.up);
            Player.transform.SetPositionAndRotation(leadCar.TransformPoint(new Vector3(.02f, Floor + .025f, 0f)),
                Quaternion.LookRotation(forward));
        }

        void ReleasePassenger()
        {
            if (!carrying) return;
            carrying = false;
            Player.Motor.enabled = motorWasEnabled;
            Physics.SyncTransforms();
        }

        void SampleTrain(float time) => timetable.SampleAnimation(rollingStock.gameObject, time);

        void SetDoors(float amount)
        {
            float slide = Mathf.SmoothStep(0f, DoorTravel, Mathf.Clamp01(amount));
            doorForward.position = leadCar.TransformPoint(forwardClosed + Vector3.forward * slide);
            doorAft.position = leadCar.TransformPoint(aftClosed + Vector3.back * slide);
            doorway.enabled = amount < .88f;
        }

        void PlacePlayer(Vector3 position, Quaternion orientation, bool captureSpawn)
        {
            var motor = Player.Motor;
            bool active = motor.enabled;
            if (active) motor.enabled = false;
            Player.transform.SetPositionAndRotation(position, orientation);
            if (active) motor.enabled = true;
            Player.Movement.StopTurning();
            if (captureSpawn) Player.Movement.CaptureSpawn();
            Physics.SyncTransforms();
        }

        void Finish()
        {
            Player.Movement.CaptureSpawn();
            EndControl();
            RestoreTraffic();
            Enter(Stage.Complete);
        }

        void ReturnToStation()
        {
            ReleasePassenger();
            SampleTrain(0f);
            SetDoors(0f);
            PlacePlayer(departure.position, departure.rotation, true);
            EndControl();
            input.orbitCamera.ResetView();
            Enter(Stage.AtStation);
        }

        void RecoverAtCourt()
        {
            ReleasePassenger();
            SampleTrain(timetable.length);
            SetDoors(1f);
            Transform landing = walkToCourt[walkToCourt.Length - 1];
            PlacePlayer(landing.position, landing.rotation, true);
            input.orbitCamera.ResetView();
            Finish();
        }

        void EndControl()
        {
            if (!InSequence) return;
            command = default;
            input.SetSceneInput(null);
            shots.End();
        }

        void RestoreTraffic()
        {
            if (changedTraffic && cityTraffic) cityTraffic.SetActive(wasRunningCityTrain);
            changedTraffic = false;
        }

        void OnReset()
        {
            if (InSequence) ReturnToStation();
        }

        void OnEnable()
        {
            if (!ready || !input || !input.actor || Phase != Stage.AtStation) return;
            Player.CombatReset += OnReset;
            if (wasRunningCityTrain && cityTraffic)
            {
                cityTraffic.SetActive(false);
                changedTraffic = true;
            }
        }

        void OnDisable()
        {
            if (boardPrompt) boardPrompt.enabled = false;
            if (!ready) return;
            if (input && input.actor)
            {
                Player.CombatReset -= OnReset;
                if (InSequence) RecoverAtCourt();
            }
            RestoreTraffic();
        }
    }
}
