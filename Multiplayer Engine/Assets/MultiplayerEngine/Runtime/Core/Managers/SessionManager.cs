using System;
using System.Collections.Generic;
using System.Linq;

#if UNITY_SERVICES || STEAM_SERVICES
using System.Threading.Tasks;
using Unity.Netcode;
#if UNITY_SERVICES
using Unity.Netcode.Transports.UTP;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
#endif
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Ignitives.MultiplayerEngine
{
    /// <summary>
    /// Manages multiplayer session lifecycle, including scene loading and player readiness.
    /// </summary>
    public class SessionManager : NetworkBehaviour
    {
        public static SessionManager Instance { get; private set; }

        [Header("Session Settings")]
        [Tooltip("Load scenes asynchronously.")]
        public bool loadAsync = false;

        [Tooltip("Maximum wait time for players to load (seconds).")]
        public int waitTime = 45;

        [SerializeField] private string gameSceneName = "RogueRogue_PrototypeMap_01";

        private int playersLoaded = 0;
        private int totalPlayers = 0;



        public static event Action OnAllPlayersLoaded;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            DontDestroyOnLoad(gameObject);
            Instance = this;
        }

        private void OnEnable()
        {
            // Subscribe to static event - no need to check Instance
            LobbyManagerBase.OnLobbyUpdated += OnLobbyUpdated;
        }

        private void OnDisable()
        {
            LobbyManagerBase.OnLobbyUpdated -= OnLobbyUpdated;
        }

        private bool hasGameStarted;

        private async void OnLobbyUpdated(LobbyData data)
        {
            if (hasGameStarted) return;

            if (data == null)
            {
                Debug.LogError("LobbyData is null in OnLobbyUpdated.");
                return;
            }

            if (!data.Data.TryGetValue(LobbyDataKeys.GameId, out var gameId) || string.IsNullOrEmpty(gameId))
                return;

            hasGameStarted = true;

            LoadingScreen.Instance?.ShowLoading("Connecting to server...");

            var localPlayer = data.Players.FirstOrDefault(p => p.IsLocalPlayer);
            if (localPlayer == null)
            {
                Debug.LogError("Local player not found in lobby.");
                return;
            }

            totalPlayers = data.Players.Count;

            localPlayer.Data.TryGetValue(PlayerDataKeys.PlayerCharacter, out var characterId);
            if (string.IsNullOrEmpty(characterId))
            {
                var fallback = ServiceLocator.Get<IProfileService>()?.CharacterData;
                characterId = fallback != null && fallback.Count > 0 ? fallback[0].CharacterId : null;
            }
            RuntimeSessionData.Instance.SetSelectedCharacter(characterId);

#if UNITY_SERVICES
            if (data.HostId != RuntimeSessionData.Instance.PlayerId)
            {
                JoinAllocation joinAllocation = await RelayService.Instance.JoinAllocationAsync(gameId);
                NetworkManager.Singleton.GetComponent<UnityTransport>().SetRelayServerData(AllocationUtils.ToRelayServerData(joinAllocation, "dtls"));
            }
#elif STEAM_SERVICES
            NetworkManager.Singleton.GetComponent<SteamNetworkingSocketsTransport>().ConnectToSteamID = ulong.Parse(gameId);
#endif

            if (data.HostId == RuntimeSessionData.Instance.PlayerId)
            {
                LoadingScreen.Instance?.UpdateStatus("Starting host...");
                NetworkManager.Singleton.StartHost();
                await WaitForPlayersToLoad();
            }
            else
            {
                LoadingScreen.Instance?.UpdateStatus("Joining game...");
                await Task.Delay(2000); // Small delay to ensure transport is ready
                NetworkManager.Singleton.StartClient();
                LoadingScreen.Instance?.UpdateStatus("Waiting for host...");
            }
        }

        private async Task WaitForPlayersToLoad()
        {
            var timeout = TimeSpan.FromSeconds(waitTime);
            var startTime = DateTime.UtcNow;

            while (playersLoaded < totalPlayers && (DateTime.UtcNow - startTime) < timeout)
            {
                await Task.Delay(1000);

                playersLoaded = NetworkManager.Singleton.ConnectedClientsList.Count;
                float progress = totalPlayers > 0 ? (float)playersLoaded / totalPlayers : 0f;
                LoadingScreen.Instance?.UpdateStatus($"Waiting for players... {playersLoaded}/{totalPlayers}");
                LoadingScreen.Instance?.SetProgress(progress * 0.5f); // First 50% is player connection
            }

            if (playersLoaded < totalPlayers)
            {
                Debug.LogWarning("Timeout reached. Not all players loaded, proceeding.");
            }

            await Task.Delay(1000); // Ensure all clients are ready

            LoadingScreen.Instance?.UpdateStatus("Loading game...");
            LoadingScreen.Instance?.SetProgress(0.6f); // Scene loading starts at 60%
            LoadNewScene(gameSceneName); // Replace with dynamic scene selection if needed (e.g., from lobby data > GameMode)
        }

        private void OnSceneLoadCompleted(string sceneName, LoadSceneMode loadSceneMode, List<ulong> clientsCompleted, List<ulong> clientsTimedOut)
        {
            // Unsubscribe to prevent multiple calls
            NetworkManager.SceneManager.OnLoadEventCompleted -= OnSceneLoadCompleted;

            if (IsServer)
            {
                playersLoaded = clientsCompleted.Count;
                totalPlayers = NetworkManager.ConnectedClients.Count;

                if (playersLoaded >= totalPlayers)
                {
                    HideLoadingRpc();
                }
            }
        }

        public void LoadNewScene(string sceneName)
        {
            if (!IsServer)
            {
                return;
            }

            NetworkManager.SceneManager.OnLoadEventCompleted += OnSceneLoadCompleted;
            NetworkManager.SceneManager.LoadScene(sceneName, LoadSceneMode.Single);
        }

        [Rpc(SendTo.Everyone)]
        private void HideLoadingRpc()
        {
            OnAllPlayersLoaded?.Invoke();
            LoadingScreen.Instance?.HideLoading();

            playersLoaded = 0;
            totalPlayers = 0;
        }
    }
}
#endif
