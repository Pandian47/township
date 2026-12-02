using System;
using System.Collections.Generic;
using TownBuilder.Domain;
using UnityEngine;

namespace TownBuilder
{
    /// <summary>
    /// The train in the Town scene. A train comes out of the mountain with crates, the player loads them, then sends the train off;
    /// it returns after a travel time (also while the app is closed) and the player collects the reward of every loaded crate
    /// (coins, XP, sometimes a material). Then it goes into the mountain and the next train comes out. The rules live in
    /// <see cref="Train"/>; <see cref="TrainMover"/> draws the train and tells this controller (through probes) where it is.
    /// </summary>
    public sealed class TrainController : MonoBehaviour
    {
        [SerializeField] private TownBuildingController buildings;
        [SerializeField] private float refreshInterval = 0.25f;
        [Tooltip("Badge shown above the station until it opens.")]
        [SerializeField] private Sprite lockIcon;
        [SerializeField] private float lockIconScale = 0.55f;

        private Town _town;
        private Train _train;
        private Inventory _inventory;
        private Wallet _wallet;
        private PlayerProgress _progress;
        private GameContent _content;
        private IClock _clock;
        private Func<string, bool> _isBuilt;
        private Func<List<OrderCandidate>> _candidates;
        private readonly System.Random _random = new System.Random();
        private float _nextRefresh;
        private SpriteRenderer _lockBadge;
        private bool _wasOpen;

        public event Action<string> Notification;
        public event Action Modified;
        /// <summary>The travelling train is back at the station with its rewards (before it has finished driving in).</summary>
        public event Action Arrived;
        /// <summary>A new train came out of the mountain with fresh crates.</summary>
        public event Action Emerged;
        public event Action<int> CrateFilled;
        /// <summary>The reward of a crate was collected (index).</summary>
        public event Action<int> CrateCollected;
        /// <summary>Every reward is collected: the train goes into the mountain.</summary>
        public event Action HeadingToMountain;
        /// <summary>The train left (true when it was completely filled).</summary>
        public event Action<bool> Departed;
        public event Action Failed;
        /// <summary>Coins/XP earned at the station, for world effects.</summary>
        public event Action<WorldReward> Rewarded;

        public Train Train => _train;
        public long NowUnixMs => _clock.UtcNowUnixMs;

        /// <summary>Set by <see cref="TrainMover"/>: the train stands still at the platform (loading and collecting wait for this).</summary>
        public Func<bool> PlatformProbe { get; set; }

        /// <summary>Set by <see cref="TrainMover"/>: the train is out of sight inside the mountain (the next train waits for this).</summary>
        public Func<bool> InsideMountainProbe { get; set; }

        /// <summary>The train stands at the platform right now (so crates can be loaded or collected).</summary>
        public bool TrainAtPlatform => _train != null && _train.IsAtStation && (PlatformProbe == null || PlatformProbe());

        public void Initialize(Town town, Train train, Inventory inventory, Wallet wallet, PlayerProgress progress, GameContent content,
            IClock clock, Func<string, bool> isBuilt, Func<List<OrderCandidate>> candidates)
        {
            _town = town;
            _train = train;
            _inventory = inventory;
            _wallet = wallet;
            _progress = progress;
            _content = content;
            _clock = clock;
            _isBuilt = isBuilt;
            _candidates = candidates;
            _progress.LeveledUp += OnLeveledUp;
            _wasOpen = IsOpen;
            Tick();
        }

        private void OnDestroy()
        {
            if (_progress != null) _progress.LeveledUp -= OnLeveledUp;
        }

        private void OnLeveledUp(int level)
        {
            if (_wasOpen || !IsOpen) return;
            _wasOpen = true;
            Notification?.Invoke("The Train Station is open! Your first train is arriving.");
            Tick();
        }

        // ------------------------------------------------------------------ Queries

        /// <summary>The Train Station building (open or not), or null.</summary>
        public string StationBuildingId
        {
            get
            {
                if (_town == null) return null;
                foreach (var b in _town.Buildings)
                    if (b.DefinitionId == _content.TrainStationId && (_isBuilt == null || _isBuilt(b.InstanceId))) return b.InstanceId;
                return null;
            }
        }

        /// <summary>Level at which the station opens (its building's unlock level).</summary>
        public int UnlockLevel => _content.TryGetBuilding(_content.TrainStationId, out var def) ? def.UnlockLevel : 1;

        /// <summary>The station exists and the player's level is high enough: the train runs.</summary>
        public bool IsOpen => StationBuildingId != null && _progress != null && _progress.IsUnlocked(UnlockLevel);

        /// <summary>The open station's instance id (null while closed or missing).</summary>
        public string StationId => IsOpen ? StationBuildingId : null;

        public bool HasStation => StationId != null;

        /// <summary>True for the station building, also while it's still closed (so its panel can say when it opens).</summary>
        public bool IsStation(string instanceId) => instanceId != null && instanceId == StationBuildingId;

        public long RemainingMs => _train.RemainingMs(NowUnixMs);

        public bool HasItemsFor(int index) =>
            index >= 0 && index < _train.Crates.Count && _inventory.Count(_train.Crates[index].ItemId) >= _train.Crates[index].Amount;

        /// <summary>The Train Station's view (the platform the train stands beside), if it exists.</summary>
        public bool TryGetStationView(out BuildingView view)
        {
            view = null;
            string id = StationBuildingId;
            return id != null && buildings != null && buildings.TryGetView(id, out view);
        }

        /// <summary>
        /// v0.45.20: the picture of what a crate brings back (its building material's icon), or null when it only pays coins and XP.
        /// </summary>
        public Sprite RewardIconFor(int index)
        {
            if (_train == null || _content == null || index < 0 || index >= _train.Crates.Count) return null;
            var id = _train.Crates[index].MaterialId;
            return id != null && _content.TryGetItem(id, out var item) ? item.Icon : null;
        }

        public long FullTrainBonus => TrainCrateGenerator.FullTrainBonus(_train.Crates, _content.TrainFullBonusFraction);

        // ------------------------------------------------------------------ Commands

        public CrateFillResult Fill(int index)
        {
            var result = _train.TryFill(index, _inventory);
            if (result == CrateFillResult.MissingItems)
            {
                var crate = _train.Crates[index];
                Notification?.Invoke($"You need {crate.Amount} {_content.ItemName(crate.ItemId)} for this crate.");
                Failed?.Invoke();
                return result;
            }

            if (result != CrateFillResult.Filled) return result;

            // The items are on the train; the reward comes when the train is back.
            Notification?.Invoke(_train.AllFilled
                ? $"All crates loaded! Send the train for a bonus of {FullTrainBonus:N0} coins."
                : $"Crate loaded ({_train.FilledCount}/{_train.Crates.Count}). Its reward comes when the train is back.");
            CrateFilled?.Invoke(index);
            Modified?.Invoke();
            return result;
        }

        /// <summary>
        /// Collects the reward of one loaded crate once the train is back: coins, XP and its material (if the barn has room for it,
        /// otherwise nothing is taken). When the last reward is collected the train goes into the mountain.
        /// </summary>
        public CrateCollectResult Collect(int index)
        {
            if (_train.Phase != TrainPhase.Collecting) return CrateCollectResult.NotCollecting;
            if (index < 0 || index >= _train.Crates.Count) return CrateCollectResult.NoSuchCrate;
            var pending = _train.Crates[index];
            if (!pending.RewardPending) return CrateCollectResult.NothingToCollect;
            if (pending.MaterialId != null && !_inventory.CanAdd(pending.MaterialAmount))
            {
                Notification?.Invoke($"Your barn is full. Make room for {pending.MaterialAmount} {_content.ItemName(pending.MaterialId)} first.");
                Failed?.Invoke();
                return CrateCollectResult.NothingToCollect;
            }

            var result = _train.TryCollect(index, out var crate);
            if (result != CrateCollectResult.Collected) return result;

            _wallet.AddCoins(crate.RewardCoins);
            if (crate.RewardXp > 0) _progress.AddXp(crate.RewardXp);
            var gains = new List<ItemGain>();
            string materialText = "";
            if (crate.MaterialId != null && _content.TryGetItem(crate.MaterialId, out var material) &&
                _inventory.TryAdd(crate.MaterialId, crate.MaterialAmount))
            {
                gains.Add(new ItemGain(material, crate.MaterialAmount));
                materialText = $"   +{crate.MaterialAmount} {material.DisplayName}";
            }

            Notification?.Invoke($"Collected   +{crate.RewardCoins:N0} coins   +{crate.RewardXp} XP{materialText}");
            CrateCollected?.Invoke(index);
            var station = StationId;
            if (station != null) Rewarded?.Invoke(new WorldReward(station, gains, (int)crate.RewardXp, (int)crate.RewardCoins));
            Modified?.Invoke();
            BeginTurnaroundIfDone();
            return result;
        }

        /// <summary>When nothing is left to collect, the train goes into the mountain and the next one is on its way.</summary>
        private void BeginTurnaroundIfDone()
        {
            if (_train.Phase != TrainPhase.Collecting || _train.PendingCollectCount > 0) return;
            if (!_train.BeginTurnaround(NowUnixMs, _content.TrainTurnaroundSeconds * 1000L)) return;
            Notification?.Invoke("All collected. The train is heading into the mountain; a new one will be here soon.");
            HeadingToMountain?.Invoke();
            Modified?.Invoke();
        }

        /// <summary>Sends the train away. A completely filled train pays the bonus.</summary>
        public bool SendOff()
        {
            if (_train.Phase != TrainPhase.Loading) return false;
            bool full = _train.AllFilled;
            long bonus = full ? FullTrainBonus : 0;
            _train.SendOff(NowUnixMs, _content.TrainTravelSeconds * 1000L);
            if (bonus > 0)
            {
                _wallet.AddCoins(bonus);
                var station = StationId;
                if (station != null) Rewarded?.Invoke(new WorldReward(station, null, 0, (int)bonus));
            }

            Notification?.Invoke(full
                ? $"The train is off!   Bonus +{bonus:N0} coins. Back in {FieldPanel.FormatDuration(_content.TrainTravelSeconds * 1000L)}."
                : $"The train is off. Back in {FieldPanel.FormatDuration(_content.TrainTravelSeconds * 1000L)}.");
            Departed?.Invoke(full);
            RefreshSprite();
            Modified?.Invoke();
            return true;
        }

        /// <summary>Brings the train back now (call after a rewarded ad was watched).</summary>
        public bool CallNow()
        {
            if (!_train.ArriveNow(NowUnixMs)) return false;
            Tick();
            Modified?.Invoke();
            return true;
        }

        // ------------------------------------------------------------------ Internals

        private void Update()
        {
            if (_train == null || Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + refreshInterval;
            Tick();
        }

        private void Tick()
        {
            if (!HasStation)
            {
                RefreshSprite();
                return;
            }

            // A travelling train that is due is back (it still has to drive in, the mover plays that).
            if (_train.UpdateArrival(NowUnixMs))
            {
                Notification?.Invoke(_train.PendingCollectCount > 0
                    ? "The train is back! Tap the Train Station to collect the rewards."
                    : "The train is back, but nothing was loaded on it.");
                Arrived?.Invoke();
                Modified?.Invoke();
            }

            // Back at the platform with nothing to collect: straight into the mountain.
            if (_train.Phase == TrainPhase.Collecting && _train.PendingCollectCount == 0 && TrainAtPlatform) BeginTurnaroundIfDone();

            // The next train comes out of the mountain once it is due and the last one is out of sight inside it.
            if (_train.Phase == TrainPhase.Turnaround && NowUnixMs >= _train.ArrivesAtUnixMs && (InsideMountainProbe == null || InsideMountainProbe()) &&
                _train.UpdateTurnaround(NowUnixMs, MakeCrates))
            {
                Notification?.Invoke("A new train is here! Tap the Train Station to load the crates.");
                Emerged?.Invoke();
                Modified?.Invoke();
            }

            RefreshSprite();
        }

        private IReadOnlyList<TrainCrate> MakeCrates()
        {
            var materials = new List<string>();
            foreach (var m in _content.Materials)
                if (m != null && !string.IsNullOrEmpty(m.Id)) materials.Add(m.Id);
            return TrainCrateGenerator.Generate(_candidates(), _content.TrainCrates, _content.TrainCoinMultiplier, _content.TrainXpDivisor,
                _random, materials, _content.TrainMaterialChance);
        }

        /// <summary>
        /// The station always keeps its own (empty-platform) picture; the train itself is drawn by <see cref="TrainMover"/>.
        /// Only the padlock badge depends on the station's state.
        /// </summary>
        private void RefreshSprite() => RefreshLockBadge();

        /// <summary>Lock badge above the station while it's closed.</summary>
        private void RefreshLockBadge()
        {
            string building = StationBuildingId;
            bool show = building != null && !IsOpen && lockIcon != null;
            if (!show)
            {
                if (_lockBadge != null) _lockBadge.enabled = false;
                return;
            }

            if (!buildings.TryGetView(building, out var view)) return;
            if (_lockBadge == null || _lockBadge.transform.parent != view.transform)
            {
                if (_lockBadge != null) Destroy(_lockBadge.gameObject);
                var go = new GameObject("LockBadge");
                go.transform.SetParent(view.transform, false);
                _lockBadge = go.AddComponent<SpriteRenderer>();
                _lockBadge.sprite = lockIcon;
                _lockBadge.sortingLayerName = SortingLayers.WorldUI;
                float top = view.SpriteRenderer.bounds.max.y - view.transform.position.y;
                float centre = view.SpriteRenderer.bounds.center.x - view.transform.position.x;
                FloatBob.Place(go.transform, new Vector3(centre, top + 0.3f, 0f));
                go.transform.localScale = Vector3.one * lockIconScale;
            }

            _lockBadge.enabled = true;
        }

        public bool LockBadgeVisible => _lockBadge != null && _lockBadge.enabled;
    }
}
