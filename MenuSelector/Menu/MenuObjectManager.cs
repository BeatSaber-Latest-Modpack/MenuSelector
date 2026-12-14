using System.Collections.Generic;
using System.Linq;
using IPA.Config;
using MenuSelector.Utilities;
using SiraUtil.Affinity;
using SiraUtil.Logging;
using UnityEngine;
using UnityEngine.PlayerLoop;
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

    public IEnumerable<MenuEnvironmentObjects> MenuEnvironmentObjects => menuEnvironmentManager._data;
    public IEnumerable<string> MenuEnvironmentNames => menuEnvironmentManager._data.Select(x => x.wrapper.name);

    [AffinityPostfix]
    [AffinityPatch(typeof(MultiplayerLobbyAvatarPlaceManager), nameof(MultiplayerLobbyAvatarPlaceManager.Activate))]
    public void AvatarPlaceManagerActivatePostfix(MultiplayerLobbyAvatarPlaceManager __instance)
    {
        avatarPlaceManager = __instance;
        UpdateAvatarPlaceVisibility();
    }

    private readonly HashSet<Renderer> hiddenRenderers = [];
    private MultiplayerLobbyAvatarPlaceManager? avatarPlaceManager;

    private bool ShouldHideAvatarPlaces =>
        pluginConfig.Enabled && pluginConfig.LobbyEnvironment != GetVanillaEnvironment(Lobby)?.wrapper.name;

    private void UpdateAvatarPlaceVisibility()
    {
        if (!ShouldHideAvatarPlaces)
        {
            foreach (var renderer in hiddenRenderers)
            {
                if (renderer != null)
                {
                    renderer.enabled = true;
                }
            }

            hiddenRenderers.Clear();
            return;
        }

        if (avatarPlaceManager == null || avatarPlaceManager._allPlaces == null)
        {
            return;
        }

        foreach (var place in avatarPlaceManager._allPlaces)
        {
            if (place == null)
            {
                continue;
            }

            foreach (var renderer in place.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.enabled)
                {
                    renderer.enabled = false;
                    hiddenRenderers.Add(renderer);
                }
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

    public void Refresh()
    {
        UpdateAvatarPlaceVisibility();

        var currentType = menuEnvironmentManager._prevMenuEnvironmentType;
        if (currentType == None)
        {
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