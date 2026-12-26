using System;
using System.Reflection;
using Comfort.Common;
using EFT;
using EFT.Ballistics;
using EFT.Interactive;
using EFT.InventoryLogic;
using SPTushonka.Reflection.Patching;

namespace OpenSesame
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
                if (door == null)
                {
                    return;
                }

                var weapon = damageInfo.Weapon;
                var weaponId = weapon != null ? weapon.TemplateId.ToString() : string.Empty;
                // SourceId can be null (melee, some shotgun/other damage sources).
                var ammoId = damageInfo.SourceId?.ToString() ?? string.Empty;

                if (Plugin.LogDoorHits.Value)
                {
                    Plugin.LogSource.LogWarning(
                        $"[OpenSesame] door hit | damageType={damageInfo.DamageType} ammoId={ammoId} weaponId={weaponId} " +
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

                var matches = damageInfo.DamageType == EDamageType.Melee
                    ? weaponId.Length > 0 && RemoteConfig.IsBreachMelee(weaponId)
                    : RemoteConfig.IsBreachAmmo(ammoId);
                if (!matches)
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
                Plugin.LogSource.LogError("[OpenSesame] hit patch failed: " + e);
            }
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
