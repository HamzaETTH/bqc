program bqc;

uses
  Winapi.Windows,
  Vcl.Forms,
  Vcl.Themes,
  Vcl.Styles,
  MainForm in 'src\Presentation\MainForm.pas' {FormMain},
  Bluetooth.WinAPI in 'src\Infrastructure\Bluetooth\Bluetooth.WinAPI.pas',
  Bluetooth.Types in 'src\Domain\Bluetooth.Types.pas',
  Bluetooth.Interfaces in 'src\Domain\Bluetooth.Interfaces.pas',
  Bluetooth.ConnectionStrategies in 'src\Application\Bluetooth.ConnectionStrategies.pas',
  Bluetooth.PairingStrategies in 'src\Application\Bluetooth.PairingStrategies.pas',
  Bluetooth.PairingService in 'src\Application\Bluetooth.PairingService.pas',
  Bluetooth.EventDebouncer in 'src\Application\Bluetooth.EventDebouncer.pas',
  Bluetooth.Service in 'src\Application\Bluetooth.Service.pas',
  App.MainViewInterfaces in 'src\Application\App.MainViewInterfaces.pas',
  App.DeviceDisplayTypes in 'src\Application\App.DeviceDisplayTypes.pas',
  App.MainPresenter in 'src\Application\App.MainPresenter.pas',
  App.SettingsPresenter in 'src\Application\App.SettingsPresenter.pas',
  Bluetooth.RadioControl in 'src\Infrastructure\Bluetooth\Bluetooth.RadioControl.pas',
  Bluetooth.DeviceWatcher in 'src\Infrastructure\Bluetooth\Bluetooth.DeviceWatcher.pas',
  Bluetooth.DeviceMonitors in 'src\Infrastructure\Bluetooth\Bluetooth.DeviceMonitors.pas',
  Bluetooth.WinRTDeviceQuery in 'src\Infrastructure\Bluetooth\Bluetooth.WinRTDeviceQuery.pas',
  Bluetooth.DeviceRepository in 'src\Infrastructure\Bluetooth\Bluetooth.DeviceRepository.pas',
  Bluetooth.ConnectionExecutor in 'src\Infrastructure\Bluetooth\Bluetooth.ConnectionExecutor.pas',
  Bluetooth.AdapterQuery in 'src\Infrastructure\Bluetooth\Bluetooth.AdapterQuery.pas',
  Bluetooth.DeviceConverter in 'src\Infrastructure\Bluetooth\Bluetooth.DeviceConverter.pas',
  Bluetooth.BatteryQuery in 'src\Infrastructure\Bluetooth\Bluetooth.BatteryQuery.pas',
  Bluetooth.ProfileQuery in 'src\Infrastructure\Bluetooth\Bluetooth.ProfileQuery.pas',
  App.Logger in 'src\Infrastructure\System\App.Logger.pas',
  App.AsyncExecutor in 'src\Infrastructure\System\App.AsyncExecutor.pas',
  App.SystemClock in 'src\Infrastructure\System\App.SystemClock.pas',
  App.ConfigEnums in 'src\Infrastructure\Configuration\App.ConfigEnums.pas',
  App.DeviceConfigTypes in 'src\Infrastructure\System\App.DeviceConfigTypes.pas',
  App.LayoutConfigIntf in 'src\Infrastructure\Configuration\App.LayoutConfigIntf.pas',
  App.AppearanceConfigIntf in 'src\Infrastructure\Configuration\App.AppearanceConfigIntf.pas',
  App.ConnectionConfigIntf in 'src\Infrastructure\Configuration\App.ConnectionConfigIntf.pas',
  App.NotificationConfigIntf in 'src\Infrastructure\Configuration\App.NotificationConfigIntf.pas',
  App.LogConfigIntf in 'src\Infrastructure\Configuration\App.LogConfigIntf.pas',
  App.BatteryTrayConfigIntf in 'src\Infrastructure\Configuration\App.BatteryTrayConfigIntf.pas',
  App.ProfileConfigIntf in 'src\Infrastructure\Configuration\App.ProfileConfigIntf.pas',
  App.ConfigInterfaces in 'src\Infrastructure\Configuration\App.ConfigInterfaces.pas',
  App.ConfigSectionTypes in 'src\Infrastructure\Configuration\App.ConfigSectionTypes.pas',
  App.ConfigSection.General in 'src\Infrastructure\Configuration\App.ConfigSection.General.pas',
  App.ConfigSection.Window in 'src\Infrastructure\Configuration\App.ConfigSection.Window.pas',
  App.ConfigSection.Position in 'src\Infrastructure\Configuration\App.ConfigSection.Position.pas',
  App.ConfigSection.Hotkey in 'src\Infrastructure\Configuration\App.ConfigSection.Hotkey.pas',
  App.ConfigSection.Polling in 'src\Infrastructure\Configuration\App.ConfigSection.Polling.pas',
  App.ConfigSection.Log in 'src\Infrastructure\Configuration\App.ConfigSection.Log.pas',
  App.ConfigSection.Appearance in 'src\Infrastructure\Configuration\App.ConfigSection.Appearance.pas',
  App.ConfigSection.Layout in 'src\Infrastructure\Configuration\App.ConfigSection.Layout.pas',
  App.ConfigSection.Connection in 'src\Infrastructure\Configuration\App.ConfigSection.Connection.pas',
  App.ConfigSection.Notification in 'src\Infrastructure\Configuration\App.ConfigSection.Notification.pas',
  App.ConfigSection.BatteryTray in 'src\Infrastructure\Configuration\App.ConfigSection.BatteryTray.pas',
  App.ConfigSection.Profile in 'src\Infrastructure\Configuration\App.ConfigSection.Profile.pas',
  App.SystemThemeDetector in 'src\Infrastructure\System\App.SystemThemeDetector.pas',
  App.WinRTSupport in 'src\Infrastructure\System\App.WinRTSupport.pas',
  WinRT.AsyncHelpers in 'src\Infrastructure\System\WinRT.AsyncHelpers.pas',
  App.Config in 'src\Infrastructure\Configuration\App.Config.pas',
  App.SettingsRepository in 'src\Infrastructure\Configuration\App.SettingsRepository.pas',
  App.DeviceConfigRepository in 'src\Infrastructure\System\App.DeviceConfigRepository.pas',
  App.DeviceConfigProvider in 'src\Infrastructure\System\App.DeviceConfigProvider.pas',
  App.Bootstrap in 'src\Infrastructure\System\App.Bootstrap.pas',
  App.Autostart in 'src\Infrastructure\System\App.Autostart.pas',
  UI.Theme in 'src\Presentation\UI.Theme.pas',
  UI.DeviceList in 'src\Presentation\UI.DeviceList.pas',
  UI.ListGeometry in 'src\Presentation\UI.ListGeometry.pas',
  App.DeviceFormatter in 'src\Application\App.DeviceFormatter.pas',
  App.DeviceSorter in 'src\Application\App.DeviceSorter.pas',
  App.DeviceDisplayItemBuilder in 'src\Application\App.DeviceDisplayItemBuilder.pas',
  UI.WindowPositioner in 'src\Presentation\UI.WindowPositioner.pas',
  UI.TrayManager in 'src\Presentation\UI.TrayManager.pas',
  UI.Flyout in 'src\Presentation\UI.Flyout.pas',
  UI.HotkeyManager in 'src\Presentation\UI.HotkeyManager.pas',
  UI.BatteryIconRenderer in 'src\Presentation\UI.BatteryIconRenderer.pas',
  UI.BatteryTrayManager in 'src\Presentation\UI.BatteryTrayManager.pas',
  SettingsForm in 'src\Presentation\SettingsForm.pas' {FormSettings},
  HotkeyPickerForm in 'src\Presentation\HotkeyPickerForm.pas' {FormHotkeyPicker};


{$R *.res}

const
  MUTEX_NAME = 'BluetoothQuickConnect_SingleInstance_Mutex';

var
  Mutex: THandle;

begin
  // Single instance check using named mutex
  Mutex := CreateMutex(nil, True, MUTEX_NAME);
  if GetLastError = ERROR_ALREADY_EXISTS then
  begin
    // Another instance is already running, exit silently
    CloseHandle(Mutex);
    Exit;
  end;

  try
    Application.Initialize;
    Application.MainFormOnTaskbar := True;
    Application.Title := 'Bluetooth Quick Connect';

    Application.CreateForm(TFormMain, FormMain);
    Application.Run;
  finally
    CloseHandle(Mutex);
  end;
end.
