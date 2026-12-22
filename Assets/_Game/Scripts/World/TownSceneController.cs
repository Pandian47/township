using System;
using System.Collections.Generic;
using System.Linq;
using TownBuilder.Domain;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TownBuilder
{
    /// <summary>
    /// Composition root of the Town scene: builds the domain model from the active save, hands it to the
    /// scene systems, and saves (debounced autosave + on pause/quit/leave).
    /// Works when the scene is opened directly in the Editor (creates GameRoot and loads/creates a save).
    /// v0.45.24: the game opens here straight after the loading screen (no main menu): it continues the save, starts a
    /// new town when there is none, and asks the player what to do when the save can't be used.
    /// </summary>
    public sealed class TownSceneController : MonoBehaviour
    {
        [Tooltip("Used only when the scene is played directly without going through Boot.")]
        [SerializeField] private GameContent fallbackContent;
        [SerializeField] private IsoGrid grid;
        [SerializeField] private IsoCameraController cameraController;
        [SerializeField] private TownBuildingController buildings;
        [SerializeField] private PlacementSystem placement;
        [SerializeField] private FarmingController farming;
        [SerializeField] private ProductionController production;
        [SerializeField] private ConstructionController construction;
        [SerializeField] private TownHudController hud;
        [SerializeField] private TownEffects effects;
        [SerializeField] private TrainController trainController;
        [SerializeField] private TruckController truckController;
        [SerializeField] private HappinessController happinessController;
        [SerializeField] private SeasonController seasonController;
        [SerializeField] private LandscapeController landscapeController;
        [SerializeField] private LandController landController;
        [SerializeField] private TrainMover trainMover;
        [SerializeField] private StreetLife streetLife;
        [SerializeField] private float startOrthographicSize = 6f;
        [SerializeField] private float autosaveDelaySeconds = 2f;

        private GameContext _context;
        private Town _town;
        private Wallet _wallet;
        private PlayerProgress _progress;
        private FarmPlots _plots;
        private Inventory _inventory;
        private StorageService _storage;
        private Factories _factories;
        private ConstructionSites _sites;
        private OrderBoard _orderBoard;
        private OrderService _orders;
        private ProgressionService _progression;
        private TaskBoard _taskBoard;
        private TaskService _tasks;
        private Train _train;
        private LandPlots _land;
        private PopulationService _population;
        private DailyRewardService _daily;
        private AchievementService _achievements;
        private WeekendEventService _events;
        private CollectionService _collections;
        private DeliveryTruck _deliveryTruck;
        private HomeCoins _homeCoins;
        private TownAudioBridge _audioBridge;
        private float _saveDueAt = -1f;

        public Town Town => _town;
        public IsoGrid Grid => grid;
        public Wallet Wallet => _wallet;
        public PlayerProgress Progress => _progress;
        public PlacementSystem Placement => placement;
        public TownHudController Hud => hud;
        public FarmingController Farming => farming;
        public Inventory Inventory => _inventory;
        public StorageService Storage => _storage;
        public ProductionController Production => production;
        public ConstructionController Construction => construction;
        public OrderService Orders => _orders;
        public ProgressionService Progression => _progression;
        public TaskService Tasks => _tasks;
        public TrainController Train => trainController;
        public TruckController Truck => truckController;
        public HappinessController Homes => happinessController;
        public SeasonController Seasons => seasonController;
        public LandscapeController Landscape => landscapeController;
        public LandController LandController => landController;
        public LandPlots Land => _land;
        /// <summary>v0.44.0: the town's population.</summary>
        public PopulationService Population => _population;
        public DailyRewardService Daily => _daily;
        public AchievementService Achievements => _achievements;
        public WeekendEventService Events => _events;
        public CollectionService Collections => _collections;
        public StreetLife StreetLife => streetLife;
        public TownEffects Effects => effects;
        public bool IsReady => _town != null;

        public const string NewerSaveMessage = "This town was saved by a newer version of Greenly.\nPlease update the game to keep playing.";
        public const string UnreadableSaveMessage = "Your saved town could not be read.\nStart a new town?";

        /// <summary>Set when this town is being replaced (dev New town): it must not autosave over the new one.</summary>
        private bool _closing;

        private void Start()
        {
            var root = GameRoot.GetOrCreate(fallbackContent);
            if (root == null) { enabled = false; return; }
            _context = root.Context;

            if (!_context.HasActiveSave)
            {
                var load = _context.ContinueGame();
                foreach (var w in load.Warnings) Debug.LogWarning($"[Save] {w}");
                if (!load.Succeeded)
                {
                    switch (load.Status)
                    {
                        case LoadStatus.NoSave:
                            _context.StartNewGame(); // first launch: a brand-new town
                            break;
                        case LoadStatus.FromNewerVersion:
                            // Never overwrite it: the player gets their town back after updating the game.
                            Debug.LogWarning("[Town] Save file is from a newer game version; refusing to overwrite it.");
                            ShowSaveProblem(NewerSaveMessage, offerNewTown: false);
                            return;
                        default:
                            Debug.LogWarning($"[Town] Save file could not be read ({load.Status}).");
                            ShowSaveProblem(UnreadableSaveMessage, offerNewTown: true);
                            return;
                    }
                }
            }

            BuildTown();
        }

        /// <summary>
        /// The save can't be played: a dialog over the (empty) town explains it. "Close game" quits (the phone's back button
        /// presses it too); for an unreadable save "New town" starts over, like the old main menu's New Game did.
        /// </summary>
        private void ShowSaveProblem(string message, bool offerNewTown)
        {
            var dialog = hud != null ? hud.Confirm : null;
            if (dialog == null)
            {
                Debug.LogError("[Town] No ConfirmDialog in the HUD; rebuild the scenes.");
                return;
            }

            Action newTown = null;
            if (offerNewTown)
                newTown = () =>
                {
                    _context.StartNewGame();
                    BuildTown();
                };
            dialog.ShowChoice(message, offerNewTown ? "New town" : null, newTown, "Close game", () => BackButtonHandler.QuitApplication?.Invoke());
        }

        private void BuildTown()
        {
            var save = _context.ActiveSave;
            var warnings = new List<string>();

            // Painted landscape first: water and roads change which cells can be built on.
            if (landscapeController != null) landscapeController.ApplySaved(TownSaveMapper.LoadLandscape(save));
            grid.Build();
            _town = new Town(grid.Bounds, grid.BlockedCells);
            _wallet = TownSaveMapper.CreateWallet(save);
            _progress = TownSaveMapper.CreateProgress(save, _context.Content.CreateLevelCurve());

            buildings.Initialize(_town, _context.Content);
            TownSaveMapper.LoadBuildings(save, _town, _context.Content, warnings);
            TownSaveMapper.EnsureFixedBuildings(_town, _context.Content, warnings);
            _sites = new ConstructionSites();
            TownSaveMapper.LoadConstruction(save, _town, _context.Content, _sites);

            // Land expansion: buildings may only be placed on owned land (existing buildings keep theirs).
            var c0 = _context.Content;
            _land = new LandPlots(grid.Bounds, c0.LandPlotSize, new PlotCoord(c0.LandStartMin.x, c0.LandStartMin.y),
                new PlotCoord(c0.LandStartMax.x, c0.LandStartMax.y));
            _land.SetReserved(c0.LandReservedAreas()); // v0.44.1: the railway side is fixed scenery, never for sale
            TownSaveMapper.LoadLand(save, _town, _land, c0);
            _town.SetLandCheck(_land.IsCellUnlocked);
            if (landscapeController != null)
            {
                landscapeController.Initialize(_town, _land);
                landscapeController.Modified += ScheduleSave;
            }

            _plots = new FarmPlots();
            _inventory = new Inventory(_context.Content.BaseStorageCapacity, _context.Content.BaseSiloCapacity);
            _inventory.SetSiloItems(_context.Content.IsSiloItem); // v0.45.55: field crops go in the silo
            TownSaveMapper.LoadFarming(save, _town, _context.Content, _plots, _inventory, warnings);
            _factories = new Factories();
            TownSaveMapper.LoadProduction(save, _town, _context.Content, _factories, warnings);
            foreach (var w in warnings) Debug.LogWarning($"[Town] {w}");

            var content = _context.Content;
            var upgrades = new StorageUpgrades(save.player.storageLevel, content.StorageExpansionCapacity,
                content.StorageExpansionBaseCost, content.StorageExpansionMaxLevel);
            _storage = new StorageService(_town, _inventory, _wallet, upgrades, content, id => !_sites.IsUnderConstruction(id),
                save.player.keptSiloStorage);
            _sites.Changed += OnConstructionChanged;
            _storage.Modified += ScheduleSave;

            placement.Initialize(_town, _wallet, _progress, _context.Content);
            if (landController != null)
            {
                landController.SetPopulation(() => _population != null ? _population.Current : 0); // v0.44.3
                landController.Initialize(_land, _inventory, _wallet, _progress, content, _context.Clock);
                landController.Modified += ScheduleSave;
            }
            placement.TownModified += ScheduleSave;

            farming.Initialize(_town, _plots, _inventory, _wallet, _progress, _context.Content, _context.Clock);
            farming.Modified += ScheduleSave;

            production.Initialize(_town, _factories, _inventory, _wallet, _progress, _context.Content, _context.Clock);
            production.SetBuiltCheck(id => !_sites.IsUnderConstruction(id));
            production.Modified += ScheduleSave;

            _progression = new ProgressionService(_progress, _wallet, content);
            construction.Initialize(_town, _sites, _wallet, _progress, content, _context.Clock);
            _population = new PopulationService(_town, content, construction); // v0.44.0
            construction.Modified += ScheduleSave;
            _orderBoard = new OrderBoard(content.OrderSlots);
            TownSaveMapper.LoadOrders(save, content, _orderBoard, warnings);
            _orders = new OrderService(_orderBoard, _inventory, _wallet, _progress, content, _context.Clock);
            _orders.Modified += ScheduleSave;
            _progress.Changed += ScheduleSave;

            _taskBoard = new TaskBoard(content.TaskSlots);
            TownSaveMapper.LoadTasks(save, content, _taskBoard, warnings);
            _tasks = new TaskService(_taskBoard, content, _wallet, _inventory, _progress, _town, farming, production, _orders, placement, trainController, _land);
            _tasks.Modified += ScheduleSave;

            var achievementBook = new AchievementBook(content.Achievements.Where(a => a != null && !string.IsNullOrEmpty(a.Id) && a.Tiers.Count > 0)
                .Select(a => a.ToSpec()));
            TownSaveMapper.LoadAchievements(save, achievementBook);
            _achievements = new AchievementService(achievementBook, content, _wallet, _progress, _town, farming, production, _orders, placement,
                trainController, _land);
            _achievements.Modified += ScheduleSave;

            _events = new WeekendEventService(TownSaveMapper.LoadEvents(save), save.events.unlockedDecorations, content, _wallet,
                _context.Clock, () => (long)System.TimeZoneInfo.Local.GetUtcOffset(System.DateTime.UtcNow).TotalMilliseconds,
                farming, production, _orders, _inventory);
            _events.Modified += ScheduleSave;

            var collectionBook = new CollectionBook(content.Collections.Where(c => c != null && !string.IsNullOrEmpty(c.Id) && c.Items.Count > 0)
                .Select(c => c.ToSpec()));
            TownSaveMapper.LoadCollections(save, collectionBook);
            _collections = new CollectionService(collectionBook, content, _wallet, farming, production, _orders, null, _inventory);
            _collections.Modified += ScheduleSave;

            _train = new Train();
            TownSaveMapper.LoadTrain(save, content, _train, warnings);
            if (trainController != null)
            {
                trainController.Initialize(_town, _train, _inventory, _wallet, _progress, content, _context.Clock,
                    id => !_sites.IsUnderConstruction(id), _orders.Candidates);
                trainController.Modified += ScheduleSave;
                if (trainMover != null) trainMover.Initialize();
            }

            _deliveryTruck = new DeliveryTruck();
            TownSaveMapper.LoadTruck(save, content, _deliveryTruck, warnings);
            if (truckController != null)
            {
                truckController.Initialize(_town, _deliveryTruck, _inventory, _wallet, _progress, content, _context.Clock,
                    id => !_sites.IsUnderConstruction(id), _orders.Candidates);
                truckController.Modified += ScheduleSave;
            }

            _homeCoins = TownSaveMapper.LoadHomeCoins(save, _town);
            if (happinessController != null)
            {
                happinessController.Initialize(_town, _homeCoins, _wallet, content, _context.Clock, id => !_sites.IsUnderConstruction(id));
                happinessController.Modified += ScheduleSave;
            }

            if (seasonController != null)
            {
                seasonController.Notification += _ => ScheduleSave(); // remember the announced season
                seasonController.Initialize(_town, _context.Clock,
                    () => (long)System.TimeZoneInfo.Local.GetUtcOffset(System.DateTime.UtcNow).TotalMilliseconds, save.lastSeason, content);
            }

            if (streetLife != null) streetLife.Initialize(_town, content);

            cameraController.SetWorldBounds(grid.WorldBounds());
            var gb = grid.Bounds;
            cameraController.SetMapGrid((Vector2)grid.FootprintAnchorWorld(new GridCoord(0, 0)), grid.AxisX, grid.AxisY,
                new RectInt(gb.MinX, gb.MinY, gb.Width, gb.Height));
            // v0.45.18: start over the town (the start land), not the middle of the (now longer) map.
            int ps = Mathf.Max(1, content.LandPlotSize);
            var townMiddle = new Vector2((content.LandStartMin.x + content.LandStartMax.x + 1) * ps * 0.5f,
                (content.LandStartMin.y + content.LandStartMax.y + 1) * ps * 0.5f);
            cameraController.SnapTo((Vector2)grid.FootprintAnchorWorld(new GridCoord(0, 0)) + grid.AxisX * townMiddle.x + grid.AxisY * townMiddle.y,
                startOrthographicSize);

            _wallet.Changed += ScheduleSave; // e.g. coins from a rewarded ad

            _audioBridge = new TownAudioBridge(_context.Audio, _town, placement, farming, production, construction, _storage, _orders, _progression, _tasks, trainController, landController);

            _daily = new DailyRewardService(TownSaveMapper.LoadDaily(save, content.DailyRewards.Count), content, _wallet, _inventory,
                _context.Clock, () => (long)System.TimeZoneInfo.Local.GetUtcOffset(System.DateTime.UtcNow).TotalMilliseconds);
            _daily.Modified += ScheduleSave;
            _audioBridge.AddDaily(_daily);
            _audioBridge.AddAchievements(_achievements);
            _audioBridge.AddEvents(_events);
            _audioBridge.AddTruck(truckController);
            _audioBridge.AddHomes(happinessController);
            _audioBridge.AddCollections(_collections);

            if (effects != null) effects.Initialize(_town, happinessController);
            if (effects != null && happinessController != null) happinessController.Rewarded += effects.ShowReward;

            hud.Initialize(placement, farming, production, construction, _orders, _progression, _storage, _wallet, _progress, _context.Content, _context.Ads);
            if (hud.BackButton != null) hud.BackButton.BeforeQuit = SaveNow; // quitting from the back button saves first
            hud.InitializeTasks(_tasks);
            if (trainController != null) hud.InitializeTrain(trainController, _context.Content, _inventory, _context.Ads);
            if (truckController != null) hud.InitializeTruck(truckController, _context.Content, _inventory, _context.Ads);
            if (happinessController != null) hud.InitializeHomes(happinessController);
            hud.InitializeSeasons(seasonController);
            hud.InitializeLandscape(landscapeController);
            if (landController != null) hud.InitializeLand(landController);
            hud.InitializePopulation(_population);
            hud.InitializeDev(this, _context.Content);
            hud.InitializeDaily(_daily);
            hud.InitializeAchievements(_achievements);
            hud.InitializeEvents(_events);
            hud.InitializeCollections(_collections);
        }

        private void OnDestroy()
        {
            _population?.Dispose();
            if (_storage != null)
            {
                _storage.Modified -= ScheduleSave;
                _storage.Dispose();
            }

            if (placement != null) placement.TownModified -= ScheduleSave;
            if (farming != null) farming.Modified -= ScheduleSave;
            if (production != null) production.Modified -= ScheduleSave;
            if (construction != null) construction.Modified -= ScheduleSave;
            if (_sites != null) _sites.Changed -= OnConstructionChanged;
            if (_orders != null) _orders.Modified -= ScheduleSave;
            if (_progress != null) _progress.Changed -= ScheduleSave;
            _progression?.Dispose();
            if (trainController != null) trainController.Modified -= ScheduleSave;
            if (truckController != null) truckController.Modified -= ScheduleSave;
            if (happinessController != null) happinessController.Modified -= ScheduleSave;
            if (landController != null) landController.Modified -= ScheduleSave;
            if (_tasks != null)
            {
                _tasks.Modified -= ScheduleSave;
                _tasks.Dispose();
            }
            if (_collections != null)
            {
                _collections.Modified -= ScheduleSave;
                _collections.Dispose();
            }

            if (_events != null)
            {
                _events.Modified -= ScheduleSave;
                _events.Dispose();
            }

            if (_achievements != null)
            {
                _achievements.Modified -= ScheduleSave;
                _achievements.Dispose();
            }
            _audioBridge?.Dispose();
            if (_wallet != null) _wallet.Changed -= ScheduleSave;
        }

        private void Update()
        {
            if (_saveDueAt >= 0f && Time.unscaledTime >= _saveDueAt) SaveNow();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) SaveNow();
        }

        private void OnApplicationQuit() => SaveNow();

        public void SaveNow()
        {
            _saveDueAt = -1f;
            if (_closing || _town == null || _context?.ActiveSave == null) return;

            try
            {
                TownSaveMapper.WriteTo(_context.ActiveSave, _town, _wallet, _progress, _plots, _inventory, _sites);
                _context.ActiveSave.player.storageLevel = _storage.Upgrades.Level;
                TownSaveMapper.WriteProduction(_context.ActiveSave, _factories);
                TownSaveMapper.WriteOrders(_context.ActiveSave, _orderBoard);
                TownSaveMapper.WriteTasks(_context.ActiveSave, _taskBoard);
                TownSaveMapper.WriteTrain(_context.ActiveSave, _train);
                TownSaveMapper.WriteTruck(_context.ActiveSave, _deliveryTruck);
                TownSaveMapper.WriteHomeCoins(_context.ActiveSave, _homeCoins);
                if (seasonController != null) _context.ActiveSave.lastSeason = (int)seasonController.Current;
                if (landscapeController != null) TownSaveMapper.WriteLandscape(_context.ActiveSave, landscapeController.Map);
                TownSaveMapper.WriteLand(_context.ActiveSave, _land);
                TownSaveMapper.WriteDaily(_context.ActiveSave, _daily.Track);
                TownSaveMapper.WriteAchievements(_context.ActiveSave, _achievements.Book);
                TownSaveMapper.WriteEvents(_context.ActiveSave, _events);
                TownSaveMapper.WriteCollections(_context.ActiveSave, _collections.Book);
                _context.SaveActive();
            }
            catch (Exception e)
            {
                // Never crash the game because of a failed save; the next autosave retries.
                Debug.LogException(e);
            }
        }

        private void ScheduleSave() => _saveDueAt = Time.unscaledTime + autosaveDelaySeconds;

        // Storage bonuses only count for finished buildings.
        private void OnConstructionChanged(string instanceId) => _storage?.Refresh();

        /// <summary>
        /// Developer mode only (<see cref="DevTools.StartNewTown"/>): replaces the saved town with a brand-new one and
        /// reloads the Town scene. Players can't reset their town.
        /// </summary>
        public void StartNewTown()
        {
            _closing = true; // this town must not autosave over the new one while the scene changes
            _context.StartNewGame();
            SceneManager.LoadScene(SceneNames.Town);
        }
    }
}
