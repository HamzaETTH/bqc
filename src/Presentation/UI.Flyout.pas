{*******************************************************}
{       Bluetooth Quick Connect                         }
{       Optional desktop flyout integration             }
{*******************************************************}

unit UI.Flyout;

interface

function StartFlyout: Boolean;
function ToggleFlyout: Boolean;

implementation

uses
  Winapi.Windows,
  System.SysUtils;

const
  TOGGLE_EVENT = 'Local\Bqc.Flyout.Toggle';

var
  FlyoutPid: DWORD;

function StartFlyout: Boolean;
var
  ExePath, CommandLine: string;
  Startup: TStartupInfo;
  Child: TProcessInformation;
begin
  ExePath := ExtractFilePath(ParamStr(0)) + 'Bqc.Flyout.exe';
  if not FileExists(ExePath) then
    Exit(False);

  CommandLine := Format('"%s" --host %d', [ExePath, GetCurrentProcessId]);
  FillChar(Startup, SizeOf(Startup), 0);
  Startup.cb := SizeOf(Startup);
  Result := CreateProcess(PChar(ExePath), PChar(CommandLine), nil, nil, False,
    0, nil, nil, Startup, Child);
  if Result then
  begin
    FlyoutPid := Child.dwProcessId;
    CloseHandle(Child.hThread);
    CloseHandle(Child.hProcess);
  end;
end;

function ToggleFlyout: Boolean;
var
  Signal: THandle;
begin
  // Shift-click always reaches the original device list.
  if (FlyoutPid = 0) or (GetKeyState(VK_SHIFT) < 0) then
    Exit(False);
  Signal := OpenEvent(EVENT_MODIFY_STATE, False, TOGGLE_EVENT);
  if Signal = 0 then
    Exit(False);
  try
    AllowSetForegroundWindow(FlyoutPid);
    Result := SetEvent(Signal);
  finally
    CloseHandle(Signal);
  end;
end;

end.
