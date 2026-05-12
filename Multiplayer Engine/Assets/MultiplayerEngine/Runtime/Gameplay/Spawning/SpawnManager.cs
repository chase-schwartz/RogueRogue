#if UNITY_SERVICES || STEAM_SERVICES
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Ignitives.MultiplayerEngine
{
    public class SpawnManager : NetworkBehaviour
    {
        [SerializeField] private Transform[] spawnPoints;
        [SerializeField] private float roundResetDelay = 3f;
        [SerializeField] private int loserMaxHealthBonus = 50;
        [SerializeField] private float fasterReloadMultiplier = 0.85f;
        [SerializeField] private float moveSpeedMultiplier = 1.30f;
        [SerializeField] private float jumpHeightMultiplier = 2.00f;
        [SerializeField] private float glassCannonDamageMultiplier = 1.30f;
        [SerializeField] private int glassCannonMaxHealthPenalty = -50;
        [SerializeField] private int recklessShotgunBonusPellets = 4;
        [SerializeField] private float recklessShotgunSpreadMultiplier = 1.30f;
        [SerializeField] private float unluckyPowerDamageMultiplier = 1.20f;
        [SerializeField] private float unluckyPowerJamChance = 0.05f;
        [SerializeField] private float ammoRegenPerSecond = 1f / 1.5f;
        [SerializeField] private float tinyBeanBodyScaleMultiplier = 0.75f;
        [SerializeField] private int tinyBeanMaxHealthPenalty = -50;
        [SerializeField] private float bigBeanBodyScaleMultiplier = 1.25f;
        [SerializeField] private int bigBeanMaxHealthBonus = 50;
        [SerializeField] private float moonBootsJumpMultiplier = 5.0f;
        [SerializeField] private float moonBootsGravityMultiplier = 0.35f;
        [SerializeField] private float unarmedHealPerSecond = 5f;
        [SerializeField] private float zooooommSpeedMultiplier = 10.34f;
        [SerializeField] private ShootableTestDummy soloRoundDummy;
        [SerializeField] private bool enableAdminUpgradePanel = true;
        [SerializeField] private int loserUpgradeOptionCount = 5;
        [SerializeField] private bool logUpgradeSelectionDiagnostics = true;

        private Dictionary<ulong, NetworkObject> spawnedCharacters = new Dictionary<ulong, NetworkObject>();
        private Dictionary<ulong, HashSet<RoundUpgradeChoice>> pendingLoserUpgradeChoices = new Dictionary<ulong, HashSet<RoundUpgradeChoice>>();
        private HashSet<ulong> pendingUpgradeLoserClientIds = new HashSet<ulong>();

        private int spawnIndex = 0;
        private bool roundResolving;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            string selectedId = RuntimeSessionData.Instance.SelectedCharacterId;
            if (string.IsNullOrEmpty(selectedId))
            {
                //can use in-game character selection system to set this value
                Debug.LogError("No character selected for spawning. Please select a character before starting the game.");
                return;
            }

            SessionManager.OnAllPlayersLoaded += () =>
            {
                SpawnCharacterForClientRpc(NetworkManager.Singleton.LocalClientId, RuntimeSessionData.Instance.SelectedCharacterId);
                NetworkManager.OnClientDisconnectCallback += DespawnCharacterForClient;
            };

            if (soloRoundDummy != null)
            {
                soloRoundDummy.OnDeath += HandleSoloDummyDeath;
            }
        }

        public override void OnNetworkDespawn()
        {
            if (soloRoundDummy != null)
            {
                soloRoundDummy.OnDeath -= HandleSoloDummyDeath;
            }

            base.OnNetworkDespawn();
        }

        private void Update()
        {
#if ENABLE_INPUT_SYSTEM
            if (!enableAdminUpgradePanel || !IsSpawned || NetworkManager.Singleton == null || !NetworkManager.Singleton.IsConnectedClient) return;
            if (Keyboard.current == null || !Keyboard.current.f10Key.wasPressedThisFrame) return;

            GameplayUIManager.Instance?.ToggleAdminUpgradePanel(this);
#endif
        }

        [Rpc(SendTo.Server)]
        public void SpawnCharacterForClientRpc(ulong clientId, FixedString32Bytes CharacterID)
        {
            if (!IsServer) return;

            GetNextSpawnPose(out Vector3 spawnPosition, out Quaternion spawnRotation);

            CharacterData characterData = PlayerProfileManager.Instance.CharacterData.First(CharacterData => CharacterData.CharacterId == CharacterID);

            GameObject newCharacter = Instantiate(characterData.CharacterPrefab, spawnPosition, spawnRotation);
            NetworkObject networkObject = newCharacter.GetComponent<NetworkObject>();

            networkObject.SpawnAsPlayerObject(clientId);
            spawnedCharacters[clientId] = networkObject;
            UpdatePlayersRemainingClientRpc(GetAliveClientIds().Count);
            ResetRoundTimerClientRpc();
        }

        public void HandlePlayerDeath(NetworkObject deadPlayerObject)
        {
            if (!IsServer || deadPlayerObject == null || roundResolving) return;
            if (IsSoloDummyMode())
            {
                HandleSoloPlayerDeath(deadPlayerObject);
                return;
            }

            ulong deadClientId = deadPlayerObject.OwnerClientId;
            if (!spawnedCharacters.ContainsKey(deadClientId))
            {
                RespawnExistingPlayer(deadPlayerObject, roundResetDelay);
                return;
            }

            List<ulong> aliveClientIds = GetAliveClientIds();
            UpdatePlayersRemainingClientRpc(aliveClientIds.Count);
            RefreshDeathSpectateTargetsClientRpc(aliveClientIds.ToArray());
            if (aliveClientIds.Count > 1)
            {
                Debug.Log($"Player {deadClientId} eliminated. {aliveClientIds.Count} players remain alive.");
                return;
            }

            if (aliveClientIds.Count == 0)
            {
                RespawnExistingPlayer(deadPlayerObject, roundResetDelay);
                return;
            }

            ulong winnerClientId = aliveClientIds[0];
            List<ulong> loserClientIds = GetLoserClientIds(winnerClientId);
            if (loserClientIds.Count == 0) return;

            Debug.Log($"Round resolved. Winner: {winnerClientId}, Losers: {string.Join(", ", loserClientIds)}");
            roundResolving = true;
            pendingUpgradeLoserClientIds = new HashSet<ulong>(loserClientIds);
            SetAllPlayersFrozen(true);
            ShowRoundResultClientRpc(winnerClientId, loserClientIds.ToArray());
            foreach (ulong loserClientId in loserClientIds)
            {
                ShowUpgradeChoiceClientRpc(loserClientId, SelectLoserUpgradeChoices(loserClientId));
            }
        }

        public void RespawnExistingPlayer(NetworkObject playerObject, float delay)
        {
            if (!IsServer || playerObject == null) return;

            StartCoroutine(RespawnExistingPlayerRoutine(playerObject, delay));
        }

        [Rpc(SendTo.Server)]
        public void SubmitLoserUpgradeChoiceRpc(RoundUpgradeChoice choice, RpcParams rpcParams = default)
        {
            if (!IsServer || !roundResolving) return;

            ulong senderClientId = rpcParams.Receive.SenderClientId;
            if (!pendingUpgradeLoserClientIds.Contains(senderClientId))
            {
                Debug.LogWarning($"Rejected upgrade choice from client {senderClientId}; client is not waiting on a loser upgrade.");
                return;
            }

            if (!IsPendingLoserUpgradeChoice(senderClientId, choice))
            {
                Debug.LogWarning($"Rejected upgrade choice {choice} from client {senderClientId}; choice was not offered.");
                return;
            }

            ApplyUpgradeToPlayer(senderClientId, choice);
            pendingLoserUpgradeChoices.Remove(senderClientId);
            pendingUpgradeLoserClientIds.Remove(senderClientId);
            HideUpgradeChoiceClientRpc(senderClientId);

            if (pendingUpgradeLoserClientIds.Count == 0)
            {
                StartCoroutine(ResolveRoundRoutine());
            }
        }

        [Rpc(SendTo.Server)]
        public void SubmitAdminUpgradeChoiceRpc(RoundUpgradeChoice choice, RpcParams rpcParams = default)
        {
            if (!IsServer || !enableAdminUpgradePanel) return;

            ulong senderClientId = rpcParams.Receive.SenderClientId;
            ApplyUpgradeToPlayer(senderClientId, choice);
        }

        private void HandleSoloPlayerDeath(NetworkObject deadPlayerObject)
        {
            if (!IsServer || deadPlayerObject == null || !IsSoloDummyMode()) return;

            ulong loserClientId = deadPlayerObject.OwnerClientId;
            if (!spawnedCharacters.ContainsKey(loserClientId))
            {
                RespawnExistingPlayer(deadPlayerObject, roundResetDelay);
                return;
            }

            Debug.Log($"Solo round resolved. Dummy won, player {loserClientId} lost.");
            roundResolving = true;
            pendingUpgradeLoserClientIds = new HashSet<ulong> { loserClientId };
            SetAllPlayersFrozen(true);
            ShowRoundResultClientRpc(ulong.MaxValue, new[] { loserClientId });
            ShowUpgradeChoiceClientRpc(loserClientId, SelectLoserUpgradeChoices(loserClientId));
        }

        public void ReportPlayerKill(NetworkObject killerObject, NetworkObject victimObject, string weaponId = "", string weaponDisplayName = "")
        {
            if (!IsServer || victimObject == null) return;

            string killerName = GetPlayerDisplayName(killerObject, "Environment");
            string victimName = GetPlayerDisplayName(victimObject, $"Player {victimObject.OwnerClientId}");
            AddKillFeedEntryClientRpc(killerName, victimName, weaponId, weaponDisplayName);

            bool hasSpectateTarget = TryGetSpectateTarget(killerObject, victimObject.OwnerClientId, out ulong spectateClientId, out string spectateName);
            ShowDeathScreenClientRpc(victimObject.OwnerClientId, killerName, weaponId, weaponDisplayName, hasSpectateTarget, spectateClientId, spectateName);
        }

        public void ReportDummyKill(NetworkObject killerObject, string dummyName = "Test Dummy", string weaponId = "", string weaponDisplayName = "")
        {
            if (!IsServer) return;

            string killerName = GetPlayerDisplayName(killerObject, "Player");
            AddKillFeedEntryClientRpc(killerName, string.IsNullOrWhiteSpace(dummyName) ? "Test Dummy" : dummyName, weaponId, weaponDisplayName);
        }

        private void HandleSoloDummyDeath(ShootableTestDummy deadDummy)
        {
            if (!IsServer || roundResolving || deadDummy != soloRoundDummy || !IsSoloDummyMode()) return;

            ulong winnerClientId = spawnedCharacters.Keys.FirstOrDefault();
            Debug.Log($"Solo round resolved. Player {winnerClientId} won, dummy lost.");
            roundResolving = true;
            pendingUpgradeLoserClientIds.Clear();
            SetAllPlayersFrozen(true);
            ShowRoundResultClientRpc(winnerClientId, System.Array.Empty<ulong>());
            StartCoroutine(ResolveSoloRoundRoutine(showUpgrade: false));
        }

        private void ApplyUpgradeToPlayer(ulong clientId, RoundUpgradeChoice choice)
        {
            if (!RoundUpgradeCatalog.Contains(choice))
            {
                Debug.LogWarning($"Rejected unknown upgrade choice: {choice}.");
                return;
            }

            if (!spawnedCharacters.TryGetValue(clientId, out NetworkObject playerObject)) return;

            PlayerUpgradeState upgradeState = playerObject != null ? playerObject.GetComponent<PlayerUpgradeState>() : null;
            if (upgradeState == null)
            {
                Debug.LogWarning("Unable to apply upgrade because the player has no PlayerUpgradeState.", playerObject);
                return;
            }

            switch (choice)
            {
                case RoundUpgradeChoice.MaxHealth:
                    upgradeState.AddMaxHealthBonus(loserMaxHealthBonus);
                    break;
                case RoundUpgradeChoice.Pellet:
                    upgradeState.AddBonusPellets(1);
                    break;
                case RoundUpgradeChoice.FasterReload:
                    upgradeState.MultiplyReloadDuration(fasterReloadMultiplier);
                    break;
                case RoundUpgradeChoice.MoveSpeed:
                    upgradeState.MultiplyMoveSpeed(moveSpeedMultiplier);
                    break;
                case RoundUpgradeChoice.JumpHeight:
                    upgradeState.MultiplyJumpHeight(jumpHeightMultiplier);
                    break;
                case RoundUpgradeChoice.ExtraJump:
                    upgradeState.AddExtraJump(1);
                    break;
                case RoundUpgradeChoice.GlassCannon:
                    upgradeState.ApplyGlassCannon(glassCannonDamageMultiplier, glassCannonMaxHealthPenalty);
                    break;
                case RoundUpgradeChoice.RecklessShotgun:
                    upgradeState.ApplyRecklessShotgun(recklessShotgunBonusPellets, recklessShotgunSpreadMultiplier);
                    break;
                case RoundUpgradeChoice.UnluckyPower:
                    upgradeState.ApplyUnluckyPower(unluckyPowerDamageMultiplier, unluckyPowerJamChance);
                    break;
                case RoundUpgradeChoice.AmmoRegen:
                    upgradeState.AddAmmoRegen(ammoRegenPerSecond);
                    break;
                case RoundUpgradeChoice.KillReload:
                    upgradeState.AddKillReload();
                    break;
                case RoundUpgradeChoice.TinyBean:
                    upgradeState.ApplyTinyBean(tinyBeanBodyScaleMultiplier, tinyBeanMaxHealthPenalty);
                    break;
                case RoundUpgradeChoice.BigBean:
                    upgradeState.ApplyBigBean(bigBeanBodyScaleMultiplier, bigBeanMaxHealthBonus);
                    break;
                case RoundUpgradeChoice.MoonBoots:
                    upgradeState.ApplyMoonBoots(moonBootsJumpMultiplier, moonBootsGravityMultiplier);
                    break;
                case RoundUpgradeChoice.UnarmedRegen:
                    upgradeState.AddUnarmedHeal(unarmedHealPerSecond);
                    break;
                case RoundUpgradeChoice.ReviveToken:
                    upgradeState.AddReviveToken();
                    break;
                case RoundUpgradeChoice.Zooooomm:
                    upgradeState.ApplyZooooomm(zooooommSpeedMultiplier);
                    break;
                case RoundUpgradeChoice.StartInvisible:
                    upgradeState.AddStartInvisible();
                    break;
                case RoundUpgradeChoice.HeadStart:
                    upgradeState.AddHeadStart();
                    break;
                case RoundUpgradeChoice.Dash:
                    upgradeState.SetActiveAbility(ActiveAbilityType.Dash);
                    break;
                case RoundUpgradeChoice.Shockwave:
                    upgradeState.SetActiveAbility(ActiveAbilityType.Shockwave);
                    break;
                case RoundUpgradeChoice.Fireball:
                    upgradeState.SetActiveAbility(ActiveAbilityType.Fireball);
                    break;
            }
        }

        private IEnumerator ResolveRoundRoutine()
        {
            yield return RunRoundCountdownRoutine(roundResetDelay);

            if (IsSoloDummyMode())
            {
                yield return ResolveSoloRoundRoutine(showUpgrade: true);
                yield break;
            }

            ResetWeaponsForNextRound();

            foreach (NetworkObject playerObject in spawnedCharacters.Values)
            {
                if (playerObject == null || !playerObject.IsSpawned) continue;

                HealthManager healthManager = playerObject.GetComponent<HealthManager>();
                if (healthManager == null) continue;

                GetNextSpawnPose(out Vector3 spawnPosition, out Quaternion spawnRotation);
                healthManager.RespawnAt(spawnPosition, spawnRotation);
            }

            roundResolving = false;
            pendingUpgradeLoserClientIds.Clear();
            pendingLoserUpgradeChoices.Clear();
            HideRoundResultClientRpc();
            ResetRoundTimerClientRpc();
            UpdatePlayersRemainingClientRpc(GetAliveClientIds().Count);
        }

        private IEnumerator ResolveSoloRoundRoutine(bool showUpgrade)
        {
            if (!showUpgrade)
            {
                yield return RunRoundCountdownRoutine(roundResetDelay);
            }

            if (!IsSoloDummyMode())
            {
                SetAllPlayersFrozen(false);
                roundResolving = false;
                pendingUpgradeLoserClientIds.Clear();
                pendingLoserUpgradeChoices.Clear();
                yield break;
            }

            ResetWeaponsForNextRound();
            soloRoundDummy.ResetForRound();

            foreach (NetworkObject playerObject in spawnedCharacters.Values)
            {
                if (playerObject == null || !playerObject.IsSpawned) continue;

                HealthManager healthManager = playerObject.GetComponent<HealthManager>();
                if (healthManager == null) continue;

                GetNextSpawnPose(out Vector3 spawnPosition, out Quaternion spawnRotation);
                healthManager.RespawnAt(spawnPosition, spawnRotation);
            }

            SetAllPlayersFrozen(false);
            roundResolving = false;
            pendingUpgradeLoserClientIds.Clear();
            pendingLoserUpgradeChoices.Clear();
            HideRoundResultClientRpc();
            ResetRoundTimerClientRpc();
            UpdatePlayersRemainingClientRpc(GetAliveClientIds().Count);
        }

        private RoundUpgradeChoice[] SelectLoserUpgradeChoices(ulong loserClientId)
        {
            IReadOnlyList<RoundUpgradeDefinition> catalog = RoundUpgradeCatalog.All;
            int optionCount = Mathf.Clamp(loserUpgradeOptionCount, 1, catalog.Count);
            List<RoundUpgradeChoice> availableChoices = new List<RoundUpgradeChoice>(catalog.Count);
            for (int i = 0; i < catalog.Count; i++)
            {
                availableChoices.Add(catalog[i].Choice);
            }

            RoundUpgradeChoice[] selectedChoices = new RoundUpgradeChoice[optionCount];
            for (int i = 0; i < optionCount; i++)
            {
                int selectedIndex = Random.Range(0, availableChoices.Count);
                selectedChoices[i] = availableChoices[selectedIndex];
                availableChoices.RemoveAt(selectedIndex);
            }

            pendingLoserUpgradeChoices[loserClientId] = new HashSet<RoundUpgradeChoice>(selectedChoices);
            return selectedChoices;
        }

        private bool IsPendingLoserUpgradeChoice(ulong clientId, RoundUpgradeChoice choice)
        {
            return pendingLoserUpgradeChoices.TryGetValue(clientId, out HashSet<RoundUpgradeChoice> choices) && choices.Contains(choice);
        }

        private List<ulong> GetAliveClientIds()
        {
            List<ulong> aliveClientIds = new List<ulong>();
            foreach (KeyValuePair<ulong, NetworkObject> spawnedCharacter in spawnedCharacters)
            {
                NetworkObject playerObject = spawnedCharacter.Value;
                if (playerObject == null || !playerObject.IsSpawned) continue;

                HealthManager healthManager = playerObject.GetComponent<HealthManager>();
                if (healthManager == null || healthManager.IsDead) continue;

                aliveClientIds.Add(spawnedCharacter.Key);
            }

            return aliveClientIds;
        }

        private List<ulong> GetLoserClientIds(ulong winnerClientId)
        {
            List<ulong> loserClientIds = new List<ulong>();
            foreach (KeyValuePair<ulong, NetworkObject> spawnedCharacter in spawnedCharacters)
            {
                if (spawnedCharacter.Key == winnerClientId) continue;

                NetworkObject playerObject = spawnedCharacter.Value;
                if (playerObject == null || !playerObject.IsSpawned) continue;

                loserClientIds.Add(spawnedCharacter.Key);
            }

            return loserClientIds;
        }

        private string GetPlayerDisplayName(NetworkObject playerObject, string fallback)
        {
            if (playerObject == null) return fallback;

            PlayerStatsUI statsUI = playerObject.GetComponentInChildren<PlayerStatsUI>(true);
            string displayName = statsUI != null ? statsUI.GetPlayerName() : null;
            if (!string.IsNullOrWhiteSpace(displayName))
            {
                return displayName;
            }

            return $"Player {playerObject.OwnerClientId}";
        }

        private bool TryGetSpectateTarget(NetworkObject preferredTarget, ulong excludedClientId, out ulong targetClientId, out string targetName)
        {
            if (IsSpectatablePlayer(preferredTarget, excludedClientId))
            {
                targetClientId = preferredTarget.OwnerClientId;
                targetName = GetPlayerDisplayName(preferredTarget, $"Player {targetClientId}");
                return true;
            }

            return TryGetSpectateTarget(excludedClientId, out targetClientId, out targetName);
        }

        private bool TryGetSpectateTarget(ulong excludedClientId, out ulong targetClientId, out string targetName)
        {
            foreach (ulong aliveClientId in GetAliveClientIds())
            {
                if (aliveClientId == excludedClientId) continue;
                if (!spawnedCharacters.TryGetValue(aliveClientId, out NetworkObject playerObject) || playerObject == null) continue;

                targetClientId = aliveClientId;
                targetName = GetPlayerDisplayName(playerObject, $"Player {aliveClientId}");
                return true;
            }

            targetClientId = ulong.MaxValue;
            targetName = string.Empty;
            return false;
        }

        private bool IsSpectatablePlayer(NetworkObject playerObject, ulong excludedClientId)
        {
            if (playerObject == null || !playerObject.IsSpawned || playerObject.OwnerClientId == excludedClientId) return false;
            if (!spawnedCharacters.TryGetValue(playerObject.OwnerClientId, out NetworkObject spawnedObject) || spawnedObject != playerObject) return false;

            HealthManager healthManager = playerObject.GetComponent<HealthManager>();
            return healthManager != null && !healthManager.IsDead;
        }

        private IEnumerator RunRoundCountdownRoutine(float duration)
        {
            int wholeSeconds = Mathf.CeilToInt(duration);
            for (int secondsRemaining = wholeSeconds; secondsRemaining > 0; secondsRemaining--)
            {
                ShowRoundCountdownClientRpc(secondsRemaining);
                float waitTime = Mathf.Min(1f, duration);
                if (waitTime > 0f)
                {
                    yield return new WaitForSeconds(waitTime);
                    duration -= waitTime;
                }
            }
        }

        private void ResetWeaponsForNextRound()
        {
            HashSet<Pickable> heldPickables = new HashSet<Pickable>();

            foreach (NetworkObject playerObject in spawnedCharacters.Values)
            {
                if (playerObject == null || !playerObject.IsSpawned)
                {
                    continue;
                }

                PlayerController playerController = playerObject.GetComponent<PlayerController>();
                if (playerController != null)
                {
                    playerController.GetHeldPickablesForReset(heldPickables);
                    playerController.ForceClearHeldWeapon();
                }
            }

            Pickable[] pickables = FindObjectsOfType<Pickable>();

            foreach (Pickable pickable in pickables)
            {
                if (pickable == null || !pickable.IsSpawned)
                {
                    continue;
                }

                if (heldPickables.Contains(pickable))
                {
                    continue;
                }

                pickable.ResetToSpawnPlacement();
            }

            foreach (Pickable heldPickable in heldPickables)
            {
                if (heldPickable == null || !heldPickable.IsSpawned)
                {
                    continue;
                }

                heldPickable.ResetToSpawnPlacement();
            }
        }

        private void SetAllPlayersFrozen(bool frozen)
        {
            foreach (NetworkObject playerObject in spawnedCharacters.Values)
            {
                if (playerObject == null || !playerObject.IsSpawned) continue;

                HealthManager healthManager = playerObject.GetComponent<HealthManager>();
                if (healthManager == null) continue;

                healthManager.SetIntermissionFrozen(frozen);
            }
        }

        private IEnumerator RespawnExistingPlayerRoutine(NetworkObject playerObject, float delay)
        {
            yield return new WaitForSeconds(delay);

            if (playerObject == null || !playerObject.IsSpawned) yield break;

            HealthManager healthManager = playerObject.GetComponent<HealthManager>();
            if (healthManager == null) yield break;

            GetNextSpawnPose(out Vector3 spawnPosition, out Quaternion spawnRotation);
            healthManager.RespawnAt(spawnPosition, spawnRotation);
        }

        private bool IsSoloDummyMode()
        {
            return spawnedCharacters.Count == 1 && soloRoundDummy != null;
        }

        private void GetNextSpawnPose(out Vector3 position, out Quaternion rotation)
        {
            Transform spawnPoint = (spawnPoints != null && spawnPoints.Length > 0)
                ? spawnPoints[spawnIndex]
                : null;

            position = spawnPoint != null ? spawnPoint.position : Vector3.zero;
            rotation = spawnPoint != null ? spawnPoint.rotation : Quaternion.identity;

            if (spawnPoints != null && spawnPoints.Length > 0)
            {
                spawnIndex = (spawnIndex + 1) % spawnPoints.Length;
            }
        }

        private void DespawnCharacterForClient(ulong clientId)
        {
            if (IsServer && spawnedCharacters.TryGetValue(clientId, out NetworkObject character))
            {
                if (character != null && character.IsSpawned)
                {
                    character.Despawn();
                }

                spawnedCharacters.Remove(clientId);
                pendingUpgradeLoserClientIds.Remove(clientId);
                pendingLoserUpgradeChoices.Remove(clientId);
                UpdatePlayersRemainingClientRpc(GetAliveClientIds().Count);
            }
        }

        [Rpc(SendTo.Everyone)]
        private void ShowRoundResultClientRpc(ulong winnerClientId, ulong[] loserClientIds)
        {
            if (NetworkManager.Singleton == null) return;

            ulong localClientId = NetworkManager.Singleton.LocalClientId;
            if (localClientId == winnerClientId)
            {
                GameplayUIManager.Instance?.ShowRoundResult("Round Won");
            }
            else if (loserClientIds != null && loserClientIds.Contains(localClientId))
            {
                GameplayUIManager.Instance?.ShowRoundResult("Round Lost");
            }
        }

        [Rpc(SendTo.Everyone)]
        private void HideRoundResultClientRpc()
        {
            GameplayUIManager.Instance?.HideRoundResult();
        }

        [Rpc(SendTo.Everyone)]
        private void ShowRoundCountdownClientRpc(int seconds)
        {
            GameplayUIManager.Instance?.ShowRoundCountdown(seconds);
        }

        [Rpc(SendTo.Everyone)]
        private void ResetRoundTimerClientRpc()
        {
            GameplayUIManager.Instance?.ResetRoundTimer();
        }

        [Rpc(SendTo.Everyone)]
        private void UpdatePlayersRemainingClientRpc(int playersRemaining)
        {
            GameplayUIManager.Instance?.SetPlayersRemaining(playersRemaining);
        }

        [Rpc(SendTo.Everyone)]
        private void RefreshDeathSpectateTargetsClientRpc(ulong[] aliveClientIds)
        {
            GameplayUIManager.Instance?.RefreshSpectateTarget(aliveClientIds);
        }

        [Rpc(SendTo.Everyone)]
        private void AddKillFeedEntryClientRpc(string killerName, string victimName, string weaponId, string weaponDisplayName)
        {
            GameplayUIManager.Instance?.AddKillFeedEntry(killerName, victimName, weaponId, weaponDisplayName);
        }

        [Rpc(SendTo.Everyone)]
        private void ShowDeathScreenClientRpc(ulong victimClientId, string killerName, string weaponId, string weaponDisplayName, bool hasSpectateTarget, ulong spectateClientId, string spectateName)
        {
            if (NetworkManager.Singleton == null || NetworkManager.Singleton.LocalClientId != victimClientId) return;

            GameplayUIManager.Instance?.ShowDeathScreen(killerName, weaponId, weaponDisplayName, hasSpectateTarget, spectateClientId, spectateName);
        }

        [Rpc(SendTo.Everyone)]
        private void ShowUpgradeChoiceClientRpc(ulong loserClientId, RoundUpgradeChoice[] choices)
        {
            ulong localClientId = NetworkManager.Singleton != null ? NetworkManager.Singleton.LocalClientId : ulong.MaxValue;
            bool shouldShow = NetworkManager.Singleton != null && localClientId == loserClientId;
            DebugUpgradeSelection($"ShowUpgradeChoiceClientRpc local={localClientId} target={loserClientId} shouldShow={shouldShow} choices={choices?.Length ?? 0}");
            if (!shouldShow) return;

            GameplayUIManager.Instance?.ShowLoserUpgradeSelection(this, choices);
        }

        [Rpc(SendTo.Everyone)]
        private void HideUpgradeChoiceClientRpc(ulong loserClientId)
        {
            if (NetworkManager.Singleton == null || NetworkManager.Singleton.LocalClientId != loserClientId) return;

            GameplayUIManager.Instance?.HideLoserUpgradeSelection();
        }

        private void DebugUpgradeSelection(string message)
        {
            if (!logUpgradeSelectionDiagnostics) return;
            Debug.Log($"[TEMP UpgradeSelection] {message}", this);
        }
    }

}
#endif
