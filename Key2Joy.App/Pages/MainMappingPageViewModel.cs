using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Key2Joy.Config;
using Key2Joy.LowLevelInput;
using Key2Joy.LowLevelInput.SimulatedGamePad;
using Key2Joy.LowLevelInput.XInput;
using Key2Joy.Mapping;
using Key2Joy.Mapping.Actions;
using Key2Joy.Mapping.Actions.Input;
using Key2Joy.Mapping.Triggers;
using Key2Joy.Util;

namespace Key2Joy.App.Pages;

public partial class MainMappingPageViewModel : ObservableObject
{
    public ObservableCollection<MappedOptionViewModel> MappedOptions { get; } = [];
    public ObservableCollection<MappingGroupViewModel> FilteredMappingGroups { get; } = [];
    public ObservableCollection<IGamePadInfo> Devices { get; } = [];

    public MappingProfile? SelectedProfile { get; private set; }

    [ObservableProperty]
    public partial bool Armed { get; set; }

    [ObservableProperty]
    public partial string ArmedButtonText { get; set; } = "Connect";

    [ObservableProperty]
    public partial string? ArmErrorMessage { get; set; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    [ObservableProperty]
    public partial string ProfileName { get; set; } = "";

    [ObservableProperty]
    public partial int DevicesCount { get; set; } = 0;

    [ObservableProperty]
    public partial int FilteredMappedOptionsCount { get; set; } = 0;

    [ObservableProperty]
    public partial bool HasSelectedMapping { get; set; } = false;

    [ObservableProperty]
    public partial bool IsDrawerOpen { get; set; } = false;

    private bool isSettingProfile;

    private MappedOptionViewModel? selectedMappedOption;

    private readonly ConfigState configState;

    public MainMappingPageViewModel()
        => this.configState = ServiceContainer.Get<IConfigManager>().GetConfigState();

    /// <returns>Why the last loaded profile couldn't be restored (another profile was loaded instead), or null.</returns>
    public MappingProfileLoadException? Initialize()
    {
        var lastLoadedProfile = MappingProfile.RestoreLastLoaded(out var loadError);

        if (lastLoadedProfile != null)
        {
            this.SetSelectedProfile(lastLoadedProfile);
        }

        return loadError;
    }

    public void RefreshMappingList()
    {
        if (this.SelectedProfile != null)
        {
            this.SetSelectedProfile(this.SelectedProfile);
        }
    }

    public void SetSelectedProfile(MappingProfile profile)
    {
        this.isSettingProfile = true;

        this.SelectedProfile = profile;
        this.configState.LastLoadedProfile = profile.FilePath;

        this.MappedOptions.Clear();

        foreach (var mappedOption in profile.MappedOptions)
        {
            // Only add top-level mapped options, children will be added as part of the parent mapped option
            if (mappedOption.IsChild)
            {
                continue;
            }

            this.MappedOptions.Add(new MappedOptionViewModel(mappedOption));
        }

        this.ProfileName = profile.Name;
        this.isSettingProfile = false;

        this.UpdateFilter();
    }

    public void AddMapping(MappedOption mappedOption)
    {
        this.SelectedProfile?.AddMapping(mappedOption);

        if (!mappedOption.IsChild)
        {
            this.MappedOptions.Add(new MappedOptionViewModel(mappedOption));
        }

        this.UpdateFilter();
    }

    public void RemoveMapping(MappedOption mappedOption)
    {
        this.SelectedProfile?.RemoveMapping(mappedOption);

        if (!mappedOption.IsChild)
        {
            var vm = this.MappedOptions.FirstOrDefault(x => x.Option == mappedOption);

            if (vm != null)
            {
                this.MappedOptions.Remove(vm);
            }
        }
        else
        {
            // Detach from parent so parent.Children is updated, then rebuild the parent VM
            // so its Children snapshot reflects the removal.
            var parentOption = mappedOption.Parent;
            mappedOption.SetParent(null);

            if (parentOption != null)
            {
                var parentVm = this.MappedOptions.FirstOrDefault(x => x.Option == parentOption);

                if (parentVm != null)
                {
                    var index = this.MappedOptions.IndexOf(parentVm);
                    this.MappedOptions[index] = new MappedOptionViewModel(parentOption);
                }
            }
        }

        this.UpdateFilter();
    }

    /// <summary>
    /// Called automatically when the Armed property changes. We use this to arm or disarm the mappings in the manager, and to refresh the device list.
    /// </summary>
    /// <param name="value"></param>
    partial void OnArmedChanged(bool value)
    {
        ArmedButtonText = value ? "Disconnect" : "Connect";

        if (value)
        {
            try
            {
                Key2JoyManager.Instance.ArmMappings(SelectedProfile);
            }
            catch (MappingArmingFailedException ex)
            {
                Armed = false;
                ArmErrorMessage = ex.Message;

                System.Media.SystemSounds.Hand.Play();
            }
        }
        else if (Key2JoyManager.Instance.GetIsArmed())
        {
            Key2JoyManager.Instance.DisarmMappings();
        }

        RefreshDevices();
    }

    [RelayCommand]
    private void RefreshDevices()
    {
        this.Devices.Clear();

        this.RefreshSimulatedDevices();
        this.RefreshPhysicalDevices();

        this.DevicesCount = this.Devices.Count;
    }

    private void RefreshPhysicalDevices()
    {
        var xInputService = ServiceContainer.Get<IXInputService>();
        xInputService.RecognizePhysicalDevices();
        var deviceIndexes = xInputService.GetActiveDevicesInfo();

        foreach (var device in deviceIndexes)
        {
            this.Devices.Add(device);
        }
    }

    private void RefreshSimulatedDevices()
    {
        var gamePadService = ServiceContainer.Get<ISimulatedGamePadService>();
        var simulatedGamePads = gamePadService.GetActiveDevicesInfo();

        foreach (var gamePad in simulatedGamePads)
        {
            this.Devices.Add(gamePad);
        }
    }

    partial void OnSearchTextChanged(string value)
        => this.UpdateFilter();

    partial void OnProfileNameChanged(string value)
    {
        if (isSettingProfile || this.SelectedProfile == null)
        {
            return;
        }

        this.SelectedProfile.Name = value;
        this.SelectedProfile.Save();
    }

    private void UpdateFilter()
    {
        this.FilteredMappingGroups.Clear();

        var filtered = this.MappedOptions
            .Where(vm => string.IsNullOrEmpty(this.SearchText)
                || vm.Option.Action?.ToString().IndexOf(this.SearchText, StringComparison.OrdinalIgnoreCase) > -1
                || vm.Option.Trigger?.ToString().IndexOf(this.SearchText, StringComparison.OrdinalIgnoreCase) > -1)
            .ToList();

        var groupType = this.configState.SelectedViewMappingGroupType;

        if (groupType == ViewMappingGroupType.None)
        {
            var group = new MappingGroupViewModel { GroupName = string.Empty, IsHeaderVisible = false };

            foreach (var vm in filtered)
            {
                group.Items.Add(vm);
            }

            this.FilteredMappingGroups.Add(group);
        }
        else
        {
            var grouped = new Dictionary<string, MappingGroupViewModel>();

            foreach (var vm in filtered)
            {
                string key;

                if (groupType == ViewMappingGroupType.Action)
                {
                    key = vm.Option.Action != null
                        ? ActionsRepository.GetAttributeForAction(vm.Option.Action)?.GroupName ?? "Other"
                        : "Other";
                }
                else
                {
                    key = vm.Option.Trigger != null
                        ? TriggersRepository.GetAttributeForTrigger(vm.Option.Trigger)?.GroupName ?? "Other"
                        : "Other";
                }

                if (!grouped.TryGetValue(key, out var grp))
                {
                    grp = new MappingGroupViewModel { GroupName = key, IsHeaderVisible = true };
                    grouped[key] = grp;
                }

                grp.Items.Add(vm);
            }

            foreach (var grp in grouped.Values)
            {
                this.FilteredMappingGroups.Add(grp);
            }
        }

        this.FilteredMappedOptionsCount = this.FilteredMappingGroups.Sum(g => g.Items.Count);
    }

    public void SelectMapping(MappedOption? option)
    {
        this.selectedMappedOption?.IsSelected = false;
        this.selectedMappedOption = null;

        if (option == null)
        {
            this.HasSelectedMapping = false;
            return;
        }

        foreach (var group in this.FilteredMappingGroups)
        {
            foreach (var vm in group.Items)
            {
                if (vm.Option.Guid == option.Guid)
                {
                    vm.IsSelected = true;
                    this.selectedMappedOption = vm;
                    this.HasSelectedMapping = true;
                    return;
                }

                foreach (var child in vm.Children)
                {
                    if (child.Option.Guid == option.Guid)
                    {
                        child.IsSelected = true;
                        this.selectedMappedOption = child;
                        this.HasSelectedMapping = true;
                        return;
                    }
                }
            }
        }
    }

    public void DeselectSelectedMapping()
        => this.SelectMapping(null);

    public MappedOption? GetSelectedMappingOption()
        => this.selectedMappedOption?.Option;

    public MappingProfile CreateNewProfile(string? nameSuffix = default)
    {
        MappingProfile profile = new($"{this.ProfileName}{nameSuffix}", this.SelectedProfile?.MappedOptions);

        this.SetSelectedProfile(profile);
        profile.Save();

        return profile;
    }

    public void HandleMappingCreated(MappedOption mappedOption)
    {
        // Children (e.g. a reverse mapping created while editing an existing mapping) are
        // stored as separate entries in the profile, so they must be added too. Mappings
        // already in the profile (e.g. when editing a child) must not be added again.
        this.EnsureInProfile(mappedOption);

        foreach (var child in mappedOption.Children)
        {
            this.EnsureInProfile(child);
        }

        var existingVm = this.MappedOptions.FirstOrDefault(vm => vm.Option == mappedOption);

        if (existingVm == null)
        {
            if (!mappedOption.IsChild)
            {
                this.MappedOptions.Add(new MappedOptionViewModel(mappedOption));
            }
        }
        else
        {
            // Rebuild the VM in-place so the UI reflects updated trigger/action/children
            var index = this.MappedOptions.IndexOf(existingVm);
            this.MappedOptions[index] = new MappedOptionViewModel(mappedOption);
        }

        this.UpdateFilter();
        this.SelectedProfile?.Save();
    }

    private void EnsureInProfile(MappedOption mappedOption)
    {
        if (this.SelectedProfile == null
            || this.SelectedProfile.MappedOptions.Any(mo => mo.Guid == mappedOption.Guid))
        {
            return;
        }

        this.SelectedProfile.AddMapping(mappedOption);
    }

    public void HandleMappingDeleted(MappedOption mappedOption)
    {
        this.RemoveMapping(mappedOption);
        this.SelectedProfile?.Save();
    }

    public void AddAllGamePadMappings(bool pressOnly = false, bool releaseOnly = false)
    {
        List<MappedOption> range = [];

        if (pressOnly)
        {
            range.AddRange(GamePadButtonAction.GetAllButtonActions(PressState.Press));
        }
        else if (releaseOnly)
        {
            range.AddRange(GamePadButtonAction.GetAllButtonActions(PressState.Release));
        }
        else
        {
            // Press (parent) + Release (child) pairs, one per button
            foreach (var pressOption in GamePadButtonAction.GetAllButtonActions(PressState.Press))
            {
                range.Add(pressOption);
                range.Add(MappedOption.GenerateReverseMapping(pressOption));
            }
        }

        this.AddMappingRange(range);
    }

    public void AddAllKeyboardMappings(bool pressOnly = false, bool releaseOnly = false)
    {
        List<MappedOption> range = [];

        if (pressOnly)
        {
            range.AddRange(KeyboardAction.GetAllButtonActions(PressState.Press));
        }
        else if (releaseOnly)
        {
            range.AddRange(KeyboardAction.GetAllButtonActions(PressState.Release));
        }
        else
        {
            // Press (parent) + Release (child) pairs, one per key
            foreach (var pressOption in KeyboardAction.GetAllButtonActions(PressState.Press))
            {
                range.Add(pressOption);
                range.Add(MappedOption.GenerateReverseMapping(pressOption));
            }
        }

        this.AddMappingRange(range);
    }

    private void AddMappingRange(IEnumerable<MappedOption> mappedOptions)
    {
        if (this.SelectedProfile == null)
        {
            return;
        }

        this.SelectedProfile.AddMappingRange(mappedOptions);

        // Rebuild navigation (Children/Parent) for all items — AddMappingRange clones options
        // so Children lists are empty; Initialize rebuilds them from ParentGuid.
        var allOptions = this.SelectedProfile.MappedOptions.ToList();
        foreach (var option in allOptions)
        {
            option.Initialize(allOptions);
        }

        this.SelectedProfile.Save();

        // Rebuild MappedOptions from the profile (same as SetSelectedProfile but without resetting profile/name)
        this.MappedOptions.Clear();

        foreach (var mappedOption in this.SelectedProfile.MappedOptions)
        {
            if (!mappedOption.IsChild)
            {
                this.MappedOptions.Add(new MappedOptionViewModel(mappedOption));
            }
        }

        this.UpdateFilter();
    }

    public void GenerateReversesForMappings(IList<MappedOption> mappedOptions)
    {
        if (this.SelectedProfile == null)
        {
            return;
        }

        var newOptions = MappedOption.GenerateReverseMappings(mappedOptions.ToList());

        foreach (var option in newOptions)
        {
            this.SelectedProfile.MappedOptions.Add(option);
        }

        this.SelectedProfile.Save();
        this.SetSelectedProfile(this.SelectedProfile);
    }

    public void MakeMappingParentless(MappedOption childOption)
    {
        if (this.SelectedProfile == null)
        {
            return;
        }

        childOption.SetParent(null);
        this.SelectedProfile.Save();
        this.SetSelectedProfile(this.SelectedProfile);
    }

    public void ChooseNewParent(MappedOption child, MappedOption newParent)
    {
        if (this.SelectedProfile == null)
        {
            return;
        }

        child.SetParent(newParent);
        this.SelectedProfile.Save();
        this.SetSelectedProfile(this.SelectedProfile);
    }
}
