using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using TownBuilder.Domain;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace TownBuilder.Tests
{
    /// <summary>
    /// v0.42.0: the same long press a player makes in the Editor (a real mouse button held on a building), watched frame by
    /// frame: the lift must take several frames and bump, not jump to its final place in one.
    /// </summary>
    public sealed class RealMouseLiftTests
    {
        private string _saveDir;
        private Mouse _mouse;
        private bool _reduceBefore;

        [SetUp]
        public void SetUp()
        {
            if (GameRoot.Current != null) Object.DestroyImmediate(GameRoot.Current.gameObject);
            _saveDir = Path.Combine(Path.GetTempPath(), "TownBuilderRealMouseTests", System.Guid.NewGuid().ToString("N"));
            GameRoot.SaveDirectoryOverride = _saveDir;
            GameRoot.ClockOverride = new ManualClock(1_700_000_000_000);
            _reduceBefore = MotionPreferences.ReduceMotion;
            MotionPreferences.ReduceMotion = false;
        }

        [TearDown]
        public void TearDown()
        {
            MotionPreferences.ReduceMotion = _reduceBefore;
            if (_mouse != null) InputSystem.RemoveDevice(_mouse);
            if (GameRoot.Current != null) Object.DestroyImmediate(GameRoot.Current.gameObject);
            GameRoot.SaveDirectoryOverride = null;
            GameRoot.ClockOverride = null;
            if (Directory.Exists(_saveDir)) Directory.Delete(_saveDir, true);
        }

        private static string PathOf(Transform t)
        {
            var path = t.name;
            for (var p = t.parent; p != null && p.parent != null; p = p.parent) path = p.name + "/" + path;
            return path;
        }

        private void SetMouse(Vector2 position, bool down)
        {
            var state = new MouseState { position = position };
            if (down) state = state.WithButton(MouseButton.Left);
            InputSystem.QueueStateEvent(_mouse, state);
        }

        [UnityTest]
        public IEnumerator RealMouse_LongPress_LiftTakesSeveralFrames_AndBumps()
        {
            SceneManager.LoadScene(SceneNames.Town);
            yield return null;
            float timeout = Time.realtimeSinceStartup + 5f;
            while (Object.FindAnyObjectByType<TownSceneController>() is not { IsReady: true } && Time.realtimeSinceStartup < timeout) yield return null;
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            var content = GameRoot.Current.Context.Content;
            content.TryGetBuilding("chicken_coop", out var def);
            scene.Wallet.AddCoins(5000);
            scene.Progress.AddXp(10_000); // the coop unlocks at level 5
            var before = scene.Town.Buildings.Select(b => b.InstanceId).ToList();
            Assert.IsTrue(scene.Placement.BeginPlacement(def));
            Assert.IsTrue(scene.Placement.Confirm());
            string id = scene.Town.Buildings.First(b => b.DefinitionId == "chicken_coop" && !before.Contains(b.InstanceId)).InstanceId;
            scene.Construction.FinishNow(id);
            yield return new WaitForSecondsRealtime(0.6f);
            var views = Object.FindAnyObjectByType<TownBuildingController>();
            Assert.IsTrue(views.TryGetView(id, out var view));
            Debug.Log($"[Real] view enabled={view.enabled} activeAndEnabled={view.isActiveAndEnabled} reduce={MotionPreferences.ReduceMotion}");

            // Batch runs have no focused Game view: let the (virtual) mouse through anyway.
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            _mouse = InputSystem.AddDevice<Mouse>();
            var pos = (Vector2)Camera.main.WorldToScreenPoint(view.Anchor + new Vector3(0f, 0.3f, 0f));
            // The level-up and daily-reward pop-ups of a fresh town are in the way: close whatever sits over the building.
            for (int i = 0; i < 8; i++)
            {
                var over = new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();
                UnityEngine.EventSystems.EventSystem.current.RaycastAll(new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current) { position = pos }, over);
                if (over.Count == 0) break;
                var t = over[0].gameObject.transform;
                while (t.parent != null && t.parent.name != "Canvas") t = t.parent;
                t.gameObject.SetActive(false);
                yield return null;
            }

            SetMouse(pos, false);
            yield return null;
            SetMouse(pos, true); // press and keep holding
            yield return null;
            yield return null;
            var hits = new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();
            if (UnityEngine.EventSystems.EventSystem.current != null)
                UnityEngine.EventSystems.EventSystem.current.RaycastAll(new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current) { position = pos }, hits);
            Debug.Log($"[Real] current={Mouse.current == _mouse} pressed={_mouse.leftButton.isPressed} pos={_mouse.position.ReadValue()} target={pos} screen={Screen.width}x{Screen.height} uiHits={hits.Count} first={string.Join(">", hits.Select(h => PathOf(h.gameObject.transform)))} pointerInput={Object.FindAnyObjectByType<PointerInput>() != null}");

            var sb = new StringBuilder();
            float start = Time.realtimeSinceStartup;
            float maxLift = float.MinValue, maxScale = 0f;
            int framesMoving = 0;
            float lastLift = -1f;
            while (Time.realtimeSinceStartup - start < 1.6f)
            {
                float lift = view.transform.position.y - view.Anchor.y;
                float scale = Mathf.Max(Mathf.Abs(view.transform.localScale.x - 1f), Mathf.Abs(view.transform.localScale.y - 1f));
                maxLift = Mathf.Max(maxLift, lift);
                maxScale = Mathf.Max(maxScale, scale);
                if (view.Lifted && !Mathf.Approximately(lift, lastLift)) framesMoving++;
                lastLift = lift;
                sb.Append($"{Time.realtimeSinceStartup - start:F2}:{lift:F3}/{scale:F2} ");
                yield return null;
            }

            SetMouse(pos, false);
            Debug.Log($"[Real] lifted={view.Lifted} maxLift={maxLift:F3} maxScaleDelta={maxScale:F3} framesWithLiftChange={framesMoving}\n[Real] {sb}");
            Assert.IsTrue(view.Lifted, "the long press picked the building up");
            Assert.Greater(framesMoving, 4, "the lift is spread over several frames");
            Assert.GreaterOrEqual(maxLift, BuildingView.LiftHeight * 1.05f, "it eases just past its height");
            Assert.Greater(maxScale, 0.02f, "with a small squash");
        }
    }
}
