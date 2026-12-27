using System;
using System.Reflection;
using Comfort.Common;
using EFT;
using EFT.Ballistics;
using EFT.Interactive;
using EFT.InventoryLogic;
using SPTushonka.Reflection.Patching;

namespace OpenWide
{
    /// <summary>
    /// Opens key-locked doors with one hit when the ammo (or melee weapon) is on the server's list.
    /// Door detection and the open sequence are adapted from dvize's BackdoorBandit (MIT).
    /// </summary>
    internal class DoorHitPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return typeof(BallisticCollider).GetMethod(nameof(BallisticCollider.ApplyHit));
        }

        [PatchPostfix]
        public static void PatchPostfix(DamageInfo damageInfo)
        {
            try
            {
                if (damageInfo.Player == null || !damageInfo.Player.iPlayer.IsYourPlayer)
                {
                    return;
                }

                var collider = damageInfo.HittedBallisticCollider;
                if (collider == null)
                {
                    return;
                }

                var door = collider.GetComponentInParent<Door>();

                var weapon = damageInfo.Weapon;
                var weaponId = weapon != null ? weapon.TemplateId.ToString() : string.Empty;
                // SourceId can be null (melee, some shotgun/other damage sources).
                var ammoId = damageInfo.SourceId?.ToString() ?? string.Empty;

                if (door == null)
                {
                    // Car trunks and safes are both "Trunk" objects (not doors).
                    var other = collider.GetComponentInParent<WorldInteractiveObject>();
                    if (other != null)
                    {
                        HandleContainer(other, damageInfo, ammoId, weaponId, collider.name);
                    }

                    return;
                }

                if (Plugin.LogDoorHits.Value)
                {
                    Plugin.LogSource.LogWarning(
                        $"[OpenWide] door hit | damageType={damageInfo.DamageType} ammoId={ammoId} weaponId={weaponId} " +
                        $"doorId={door.Id} keyId={door.KeyId} key={DescribeKey(door.KeyId)} state={door.DoorState} material={collider.TypeOfMaterial}");
                }

                RemoteConfig.EnsureLoaded();
                if (!RemoteConfig.Enabled)
                {
                    return;
                }

                var hasKey = !string.IsNullOrEmpty(door.KeyId);
                var blastAny = RemoteConfig.BlastAny;

                // Normally only doors that are still locked and have a key. "Blast open any door" also allows
                // doors that are only shut or locked without a key. Open or moving doors are always left alone.
                if (door.DoorState != EDoorState.Locked && !(blastAny && door.DoorState == EDoorState.Shut))
                {
                    return;
                }

                if (!blastAny && !hasKey)
                {
                    return;
                }

                if (!CanBreach(damageInfo.DamageType, ammoId, weaponId))
                {
                    return;
                }

                // Blacklists (keys, keycards and doors) can be switched off in SIC without deleting them.
                if (!RemoteConfig.IgnoreBlacklists
                    && ((hasKey && RemoteConfig.IsBlacklistedKey(door.KeyId)) || RemoteConfig.IsBlacklistedDoor(door.Id)))
                {
                    return;
                }

                // Keycard doors (Labs, etc.) stay closed unless SIC allows them or "blast any door" is on.
                // If the key can't be identified, leave the door alone.
                if (hasKey && !RemoteConfig.AllowKeycards && !IsPlainKey(door.KeyId))
                {
                    return;
                }

                Open(door, damageInfo.Player.AIData.Player);
            }
            catch (Exception e)
            {
                Plugin.LogSource.LogError("[OpenWide] hit patch failed: " + e);
            }
        }

        // Locked containers (car trunks, safes, ...). Safes and other containers have separate switches.
        private static void HandleContainer(WorldInteractiveObject container, DamageInfo damageInfo, string ammoId, string weaponId, string colliderName)
        {
            var name = PathOf(container.transform);
            var isSafe = name.IndexOf("safe", StringComparison.OrdinalIgnoreCase) >= 0;

            if (Plugin.LogDoorHits.Value)
            {
                Plugin.LogSource.LogWarning(
                    $"[OpenWide] container hit | type={container.GetType().Name} damageType={damageInfo.DamageType} ammoId={ammoId} weaponId={weaponId} " +
                    $"containerId={container.Id} keyId={container.KeyId} key={DescribeKey(container.KeyId)} state={container.DoorState} " +
                    $"object={name} collider={colliderName} safe={isSafe}");
            }

            RemoteConfig.EnsureLoaded();
            if (!RemoteConfig.Enabled)
            {
                return;
            }

            // "Open containers" and "Open safes" blast open any trunk or safe, locked or just shut.
            if (container.DoorState != EDoorState.Locked && container.DoorState != EDoorState.Shut)
            {
                return;
            }

            if (isSafe ? !RemoteConfig.OpenSafes : !RemoteConfig.OpenContainers)
            {
                return;
            }

            if (!CanBreach(damageInfo.DamageType, ammoId, weaponId))
            {
                return;
            }

            var hasKey = !string.IsNullOrEmpty(container.KeyId);
            if (!RemoteConfig.IgnoreBlacklists
                && ((hasKey && RemoteConfig.IsBlacklistedKey(container.KeyId)) || RemoteConfig.IsBlacklistedDoor(container.Id)))
            {
                return;
            }

            // Containers that need a keycard follow the keycard switch, same as doors.
            if (hasKey && !RemoteConfig.AllowKeycards && !IsPlainKey(container.KeyId))
            {
                return;
            }

            var player = damageInfo.Player.AIData.Player;
            container.DoorState = EDoorState.Shut;
            var usesAnimation = container.interactWithoutAnimation;
            container.interactWithoutAnimation = true;
            player.CurrentManagedState.ExecuteDoorInteraction(container, new InteractionResult(EInteractionType.Open), null, player);
            container.interactWithoutAnimation = usesAnimation;
        }

        // "Use any ammo" accepts every bullet and melee hit. Grenade fragments and explosions are not ammo, so they don't count.
        private static bool CanBreach(EDamageType damageType, string ammoId, string weaponId)
        {
            if (RemoteConfig.UseAnyAmmo && (damageType == EDamageType.Bullet || damageType == EDamageType.Melee))
            {
                return true;
            }

            return damageType == EDamageType.Melee
                ? weaponId.Length > 0 && RemoteConfig.IsBreachMelee(weaponId)
                : RemoteConfig.IsBreachAmmo(ammoId);
        }

        private static string PathOf(UnityEngine.Transform t)
        {
            var path = t.name;
            for (var i = 0; i < 4 && t.parent != null; i++)
            {
                t = t.parent;
                path = t.name + "/" + path;
            }

            return path;
        }

        private static bool IsPlainKey(string keyId)
        {
            try
            {
                var template = Singleton<ItemFactory>.Instance.ItemTemplates[keyId];
                return template != null && template.GetType().Name == "KeyTemplate";
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static string DescribeKey(string keyId)
        {
            if (string.IsNullOrEmpty(keyId))
            {
                return "none";
            }

            try
            {
                var template = Singleton<ItemFactory>.Instance.ItemTemplates[keyId];
                return template == null ? "unknown" : $"{template.Name} ({template.GetType().Name})";
            }
            catch (Exception)
            {
                return "lookup failed";
            }
        }

        // Adapted from BackdoorBandit's OpenDoorIfNotAlreadyOpen (Door case), without the Fika sync.
        private static void Open(Door door, Player player)
        {
            // "Shut" is unlocked-but-closed; then run the normal interaction without the open animation.
            door.DoorState = EDoorState.Shut;
            bool usesAnimation = door.interactWithoutAnimation;

            door.interactWithoutAnimation = true;
            player.CurrentManagedState.ExecuteDoorInteraction(door, new InteractionResult(EInteractionType.Breach), null, player);
            door.interactWithoutAnimation = usesAnimation;
        }
    }
}
