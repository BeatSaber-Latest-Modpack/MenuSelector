using System.Collections.Generic;
using System.Linq;
using MenuSelector.Utilities;
using SiraUtil.Affinity;
using SiraUtil.Logging;
using UnityEngine;
using Zenject;
using static MenuEnvironmentManager;
using static MenuEnvironmentManager.MenuEnvironmentType;

namespace MenuSelector.Menu;

internal class MenuObjectManager : IInitializable, IAffinity
{
    private readonly MenuEnvironmentManager menuEnvironmentManager;
    private readonly PluginConfig pluginConfig;
    private readonly SiraLog log;

    public MenuObjectManager(
        MenuEnvironmentManager menuEnvironmentManager,
        PluginConfig pluginConfig, SiraLog log)
    {
        this.menuEnvironmentManager = menuEnvironmentManager;
        this.pluginConfig = pluginConfig;
        this.log = log;
    }

    public IEnumerable<MenuEnvironmentObjects> MenuEnvironmentObjects => menuEnvironmentManager._data;
    public IEnumerable<string> MenuEnvironmentNames => MenuEnvironmentObjects.Select(x => x.wrapper.name);

    // The game calls ShowEnvironmentType(Default) on menu start and when leaving the multiplayer lobby,
    // and ShowEnvironmentType(Lobby) when entering it. Instead of re-tagging the vanilla environment objects
    // (which can't express "the same environment for both types"), we choose which wrapper to show here.
    [AffinityPrefix]
    [AffinityPatch(typeof(MenuEnvironmentManager), nameof(MenuEnvironmentManager.ShowEnvironmentType))]
    public bool ShowEnvironmentTypePrefix(MenuEnvironmentType menuEnvironmentType)
    {
        if (!pluginConfig.Enabled)
        {
            return true;
        }

        ShowEnvironmentForType(menuEnvironmentType);
        return false;
    }

    // Each other player's spot in the lobby gets a dark floor platform with laser strips. They're designed
    // for the lobby environment and look out of place elsewhere, so hide them when a non-lobby environment is
    // used for the lobby. Places are pooled and reused, so they're explicitly re-enabled otherwise.
    [AffinityPostfix]
    [AffinityPatch(typeof(MultiplayerLobbyAvatarPlaceManager), nameof(MultiplayerLobbyAvatarPlaceManager.Activate))]
    public void AvatarPlaceManagerActivatePostfix(MultiplayerLobbyAvatarPlaceManager __instance)
    {
        avatarPlaceManager = __instance;
        UpdateAvatarPlaceVisibility();
    }

    private MultiplayerLobbyAvatarPlaceManager? avatarPlaceManager;

    private bool ShouldHideAvatarPlaces =>
        pluginConfig.Enabled && pluginConfig.LobbyEnvironment != GetVanillaEnvironment(Lobby)?.wrapper.name;

    private void UpdateAvatarPlaceVisibility()
    {
        if (avatarPlaceManager == null || avatarPlaceManager._allPlaces == null)
        {
            return;
        }

        var visible = !ShouldHideAvatarPlaces;
        foreach (var place in avatarPlaceManager._allPlaces)
        {
            if (place == null)
            {
                continue;
            }

            foreach (var renderer in place.GetComponentsInChildren<Renderer>(true))
            {
                renderer.enabled = visible;
            }
        }
    }

    public void Initialize()
    {
        if (!MenuEnvironmentNames.Contains(pluginConfig.DefaultEnvironment))
        {
            pluginConfig.DefaultEnvironment = GetVanillaEnvironment(Default)?.wrapper.name ?? string.Empty;
        }

        if (!MenuEnvironmentNames.Contains(pluginConfig.LobbyEnvironment))
        {
            pluginConfig.LobbyEnvironment = GetVanillaEnvironment(Lobby)?.wrapper.name ?? string.Empty;
        }

        Refresh();
    }

    /// <summary>
    /// Re-applies the environment for whichever type is currently being shown, e.g. after a setting change.
    /// </summary>
    public void Refresh()
    {
        UpdateAvatarPlaceVisibility();

        var currentType = menuEnvironmentManager._prevMenuEnvironmentType;
        if (currentType == None)
        {
            // Start hasn't run yet; it will call ShowEnvironmentType itself.
            return;
        }

        if (pluginConfig.Enabled)
        {
            ShowEnvironmentForType(currentType);
        }
        else
        {
            ShowEnvironment(GetVanillaEnvironment(currentType), currentType);
        }
    }

    private void ShowEnvironmentForType(MenuEnvironmentType type)
    {
        var configuredName = type switch
        {
            Default => pluginConfig.DefaultEnvironment,
            Lobby => pluginConfig.LobbyEnvironment,
            _ => null
        };

        var environment = MenuEnvironmentObjects.FirstOrDefault(x => x.wrapper.name == configuredName)
                          ?? GetVanillaEnvironment(type);

        ShowEnvironment(environment, type);
    }

    private void ShowEnvironment(MenuEnvironmentObjects? environment, MenuEnvironmentType type)
    {
        foreach (var environmentObjects in MenuEnvironmentObjects)
        {
            if (environmentObjects.wrapper != null && environmentObjects != environment)
            {
                environmentObjects.wrapper.SetActive(false);
            }
        }

        if (environment?.wrapper != null)
        {
            environment.wrapper.SetActive(true);
        }
        else if (type != None)
        {
            log.Warn($"No menu environment found for {type}");
        }

        menuEnvironmentManager._prevMenuEnvironmentType = type;
    }

    private MenuEnvironmentObjects? GetVanillaEnvironment(MenuEnvironmentType type) =>
        MenuEnvironmentObjects.FirstOrDefault(x => x.menuEnvironmentType == type);
}
