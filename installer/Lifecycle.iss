const
  AppExe = 'KesilaCodexMonitor.exe';
  AppMutexName = 'Local\Kesila.CodexMonitor.v2';
  PipePrefix = '\\.\pipe\Kesila.CodexMonitor.Maintenance.v1.';
  PreferencesKey = 'Software\Kesila\CodexMonitor';
  StartupKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  StartupName = 'KesilaCodexMonitor';
  UninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{4C80BA7D-B501-4030-8EF0-97758B55FE92}_is1';
  CompatibleHistorySchema = 1;
  ExistingMutex = 183;
  IoPending = 997;
  OverlappedIo = $40000000;
  SecurityIdentification = $110000;
  { The 32-bit setup process uses the Win32 OVERLAPPED layout. }
  OverlappedSize = 20;
  OverlappedEventOffset = 16;
  ReparsePoint = $400;
  SlotManifest = '.kesila-payload-v1';
  DestinationConstant = '{code:PayloadDirectory}\';

var
  Guard: Integer;
  StoppedExecutable: String;
  SlotName: String;
  BackupCreated: Boolean;
  ActivePayload: Boolean;
  ActivationFailed: Boolean;
  Restarted: Boolean;
  UninstallFinished: Boolean;
  RemoveLocalData: Boolean;
  InstalledFiles: TArrayOfString;
  PreviousVersion, PreviousIcon, PreviousShortcut: String;
  HadPreviousVersion, HadPreviousIcon, RememberFailed: Boolean;

function WinCreateMutex(Attributes: Integer; InitialOwner: Boolean; Name: String): Integer;
  external 'CreateMutexW@kernel32.dll stdcall';
function WinClose(Handle: Integer): Boolean;
  external 'CloseHandle@kernel32.dll stdcall';
function WinSessionId(ProcessId: Cardinal; var SessionId: Cardinal): Boolean;
  external 'ProcessIdToSessionId@kernel32.dll stdcall';
function WinProcessId: Cardinal;
  external 'GetCurrentProcessId@kernel32.dll stdcall';
function WinOpenPipe(Name: String; Access, Share: Cardinal; Security: Integer;
  Creation, Flags: Cardinal; Template: Integer): Integer;
  external 'CreateFileW@kernel32.dll stdcall';
function WinCreateEvent(Attributes: Integer; ManualReset, InitialState: Boolean; Name: Integer): Integer;
  external 'CreateEventW@kernel32.dll stdcall';
function WinAllocate(Flags, Size: Cardinal): Integer;
  external 'GlobalAlloc@kernel32.dll stdcall';
function WinFree(Memory: Integer): Integer;
  external 'GlobalFree@kernel32.dll stdcall';
procedure CopyNativeHandle(Destination: Integer; var Source: Integer; Count: Cardinal);
  external 'RtlMoveMemory@ntdll.dll stdcall';
procedure CopyNativeByte(Destination: Integer; var Source: Byte; Count: Cardinal);
  external 'RtlMoveMemory@ntdll.dll stdcall';
procedure ReadNativeByte(var Destination: Byte; Source: Integer; Count: Cardinal);
  external 'RtlMoveMemory@ntdll.dll stdcall';
function WinWriteByte(Handle, Data: Integer; Count: Cardinal;
  Written, Overlapped: Integer): Boolean;
  external 'WriteFile@kernel32.dll stdcall';
function WinReadByte(Handle, Data: Integer; Count: Cardinal;
  Read, Overlapped: Integer): Boolean;
  external 'ReadFile@kernel32.dll stdcall';
function WinWait(Handle: Integer; Timeout: Cardinal): Cardinal;
  external 'WaitForSingleObject@kernel32.dll stdcall';
function WinOverlappedResult(Handle, Overlapped: Integer;
  var Count: Cardinal; Wait: Boolean): Boolean;
  external 'GetOverlappedResult@kernel32.dll stdcall';
function WinCancelIo(Handle, Overlapped: Integer): Boolean;
  external 'CancelIoEx@kernel32.dll stdcall';
function WinWindowProcess(Window: HWND; var ProcessId: Cardinal): Cardinal;
  external 'GetWindowThreadProcessId@user32.dll stdcall';
function WinOpenProcess(Access: Cardinal; Inherit: Boolean; ProcessId: Cardinal): Integer;
  external 'OpenProcess@kernel32.dll stdcall';
function WinProcessImage(Handle: Integer; Flags: Cardinal; Image: String; var Size: Cardinal): Boolean;
  external 'QueryFullProcessImageNameW@kernel32.dll stdcall';
function WinMoveFile(Existing, Destination: String; Flags: Cardinal): Boolean;
  external 'MoveFileExW@kernel32.dll stdcall';
function WinPathAttributes(Path: String): Cardinal;
  external 'GetFileAttributesW@kernel32.dll stdcall';

function DataDirectory: String;
begin
  Result := ExpandConstant('{localappdata}\Kesila\CodexMonitor');
end;

function BackupRoot: String;
begin
  Result := DataDirectory + '\Upgrade backups';
end;

function PayloadDirectory(Unused: String): String;
begin
  if SlotName = '' then
    SlotName := '{#AppVersion}-' + GetDateTimeString('yyyymmdd-hhnnss-zzz', '-', ':') + '-' + IntToStr(WinProcessId);
  Result := ExpandConstant('{app}\Versions\') + SlotName;
end;

function PayloadExecutable(Unused: String): String;
begin
  Result := AddBackslash(PayloadDirectory('')) + AppExe;
end;

function StartMenuShortcut: String;
begin
  Result := ExpandConstant('{userprograms}\Kesila Codex Monitor.lnk');
end;

function InstallExecutable(Existing: String): Boolean;
begin
  Result := FileExists(Existing) and (CompareText(ExtractFileName(Existing), AppExe) = 0);
end;

function PlainLocalPath(Path: String): Boolean;
var
  Attributes: Cardinal;
  I, ErrorCode: Integer;
  Part: String;
begin
  Result := False;
  if (Length(Path) < 3) or (Copy(Path, 2, 2) <> ':\') or
      (Pos(':', Copy(Path, 3, Length(Path))) <> 0) or
      (Pos('*', Path) <> 0) or (Pos('?', Path) <> 0) or
      (CompareText(Path, ExpandFileName(Path)) <> 0) then Exit;
  for I := 4 to Length(Path) do
  begin
    if (Path[I] = '\') or (I = Length(Path)) then
    begin
      if Path[I] = '\' then Part := Copy(Path, 1, I - 1)
      else Part := Copy(Path, 1, I);
      if (Part[Length(Part)] = '.') or (Part[Length(Part)] = ' ') then Exit;
      Attributes := WinPathAttributes(Part);
      if Attributes = $FFFFFFFF then
      begin
        ErrorCode := DLLGetLastError;
        if (ErrorCode <> 2) and (ErrorCode <> 3) then Exit;
      end
      else if (Attributes and ReparsePoint) <> 0 then Exit;
    end;
  end;
  Result := True;
end;

function SafeInstallPaths: Boolean;
var
  Root, Db: String;
begin
  Root := DataDirectory;
  Db := Root + '\quota-history.sqlite3';
  Result := PlainLocalPath(ExpandConstant('{app}\Versions')) and
    PlainLocalPath(PayloadDirectory('')) and
    PlainLocalPath(BackupRoot) and PlainLocalPath(Db) and PlainLocalPath(Db + '-wal') and
    PlainLocalPath(Db + '-shm') and PlainLocalPath(Db + '-journal');
end;

function RunningExecutable: String;
var
  Window: HWND;
  ProcessId, Capacity, ProcessSession, SetupSession: Cardinal;
  Handle: Integer;
  Image: String;
begin
  Result := '';
  Window := FindWindowByWindowName('Kesila Codex Monitor');
  if Window = 0 then Exit;
  if WinWindowProcess(Window, ProcessId) = 0 then Exit;
  if not WinSessionId(WinProcessId, SetupSession) then Exit;
  if not WinSessionId(ProcessId, ProcessSession) or (SetupSession <> ProcessSession) then Exit;
  Handle := WinOpenProcess($1000, False, ProcessId);
  if Handle = 0 then Exit;
  try
    Capacity := 32768;
    Image := StringOfChar(#0, Capacity);
    if WinProcessImage(Handle, 0, Image, Capacity) then
    begin
      SetLength(Image, Capacity);
      if InstallExecutable(Image) then Result := Image;
    end;
  finally
    WinClose(Handle);
  end;
end;

function TransferByte(Pipe: Integer; Write: Boolean; var Command: Byte): Boolean;
var
  Pending, Buffer, EventHandle: Integer;
  Count: Cardinal;
  Complete: Boolean;
begin
  Result := False;
  Pending := WinAllocate($40, OverlappedSize);
  Buffer := WinAllocate($40, 1);
  EventHandle := WinCreateEvent(0, True, False, 0);
  try
    if (Pending = 0) or (Buffer = 0) or (EventHandle = 0) then Exit;
    CopyNativeHandle(Pending + OverlappedEventOffset, EventHandle, 4);
    if Write then
    begin
      CopyNativeByte(Buffer, Command, 1);
      Complete := WinWriteByte(Pipe, Buffer, 1, 0, Pending);
    end
    else Complete := WinReadByte(Pipe, Buffer, 1, 0, Pending);
    if not Complete then
    begin
      if DLLGetLastError <> IoPending then Exit;
      if WinWait(EventHandle, 4000) <> 0 then
      begin
        WinCancelIo(Pipe, Pending);
        WinOverlappedResult(Pipe, Pending, Count, True);
        Exit;
      end;
    end;
    Result := WinOverlappedResult(Pipe, Pending, Count, False) and (Count = 1);
    if Result and not Write then ReadNativeByte(Command, Buffer, 1);
  finally
    if EventHandle <> 0 then WinClose(EventHandle);
    if Buffer <> 0 then WinFree(Buffer);
    if Pending <> 0 then WinFree(Pending);
  end;
end;

function AskMonitorToExit: Boolean;
var
  Pipe: Integer;
  SessionId: Cardinal;
  Command: Byte;
  Status: Integer;
begin
  Result := False;
  if not WinSessionId(WinProcessId, SessionId) then Exit;
  Pipe := WinOpenPipe(PipePrefix + IntToStr(SessionId), $C0000000, 0, 0, 3,
    OverlappedIo or SecurityIdentification, 0);
  if Pipe = -1 then
  begin
    Status := DLLGetLastError;
    Log('Could not open the monitor maintenance pipe. Windows error ' + IntToStr(Status));
    Exit;
  end;
  try
    Command := 1;
    if not TransferByte(Pipe, True, Command) then Exit;
    Result := TransferByte(Pipe, False, Command) and (Command = 1);
  finally
    WinClose(Pipe);
  end;
end;

function TryTakeGuard(var AlreadyRunning: Boolean): Boolean;
var
  Status: Integer;
begin
  AlreadyRunning := False;
  if Guard <> 0 then
  begin
    Result := True;
    Exit;
  end;
  Guard := WinCreateMutex(0, False, AppMutexName);
  Status := DLLGetLastError;
  if (Guard <> 0) and (Status = ExistingMutex) then
  begin
    WinClose(Guard);
    Guard := 0;
    AlreadyRunning := True;
  end;
  Result := Guard <> 0;
end;

function StopMonitor: Boolean;
var
  Busy: Boolean;
  Candidate: String;
  Tick: Integer;
begin
  Result := TryTakeGuard(Busy);
  if Result or not Busy then Exit;
  Candidate := RunningExecutable;
  if not AskMonitorToExit then Exit;
  StoppedExecutable := Candidate;
  for Tick := 1 to 200 do
  begin
    Sleep(100);
    Result := TryTakeGuard(Busy);
    if Result or not Busy then Exit;
  end;
end;

procedure ReleaseGuard;
begin
  if Guard = 0 then Exit;
  WinClose(Guard);
  Guard := 0;
end;

function StartMonitor(Executable: String): Boolean;
var
  RunCode: Integer;
begin
  Result := InstallExecutable(Executable) and
    Exec(Executable, '', ExtractFileDir(Executable), SW_SHOWNORMAL, ewNoWait, RunCode);
end;

procedure RestoreStoppedMonitor;
begin
  ReleaseGuard;
  if (StoppedExecutable <> '') and not CheckForMutexes(AppMutexName) then
    if not StartMonitor(StoppedExecutable) then
      Log('The previously running monitor could not be restarted.');
end;

function StopMessage: String;
begin
  Result := CustomMessage('CloseMonitorForUpgrade');
end;

function OwnedStartupExecutable: String;
var
  Current, Arguments, Path: String;
  Split: Integer;
begin
  Result := '';
  if not RegQueryStringValue(HKCU, StartupKey, StartupName, Current) then Exit;
  Current := Trim(Current);
  if Current = '' then Exit;
  if Current[1] = '"' then
  begin
    Delete(Current, 1, 1);
    Split := Pos('"', Current);
    if (Split = 0) or (Split = Length(Current)) then Exit;
    Path := Copy(Current, 1, Split - 1);
    Arguments := Copy(Current, Split + 1, Length(Current));
    if (Arguments[1] <> ' ') and (Arguments[1] <> #9) then Exit;
  end
  else
  begin
    Split := Pos(' ', Current);
    if Split = 0 then Split := Pos(#9, Current);
    if Split = 0 then Exit;
    Path := Copy(Current, 1, Split - 1);
    Arguments := Copy(Current, Split + 1, Length(Current));
  end;
  if (CompareText(ExtractFileName(Path), AppExe) = 0) and
    (CompareText(Trim(Arguments), '--startup') = 0) and
    ((Copy(Path, 1, 2) = '\\') or (Copy(Path, 2, 2) = ':\')) then
    Result := Path;
end;

function BackUpLocalData: Boolean;
var
  DataPath, Target, Entry: String;
  Code: Integer;
  HasPreferences, HasDatabase: Boolean;
  Names: TArrayOfString;
  Index: Integer;
begin
  Result := BackupCreated;
  if Result then Exit;
  DataPath := DataDirectory;
  SetArrayLength(Names, 4);
  Names[0] := 'quota-history.sqlite3';
  Names[1] := 'quota-history.sqlite3-wal';
  Names[2] := 'quota-history.sqlite3-shm';
  Names[3] := 'quota-history.sqlite3-journal';
  HasPreferences := RegKeyExists(HKCU, PreferencesKey);
  HasDatabase := False;
  for Index := 0 to GetArrayLength(Names) - 1 do
    if FileExists(AddBackslash(DataPath) + Names[Index]) then HasDatabase := True;
  if not HasPreferences and not HasDatabase then
  begin
    Result := True;
    Exit;
  end;

  Target := AddBackslash(BackupRoot) + 'upgrade-' + SlotName;
  if not PlainLocalPath(Target) or DirExists(Target) or not ForceDirectories(BackupRoot) or not CreateDir(Target) then Exit;
  for Index := 0 to GetArrayLength(Names) - 1 do
  begin
    Entry := AddBackslash(DataPath) + Names[Index];
    if FileExists(Entry) and not CopyFile(Entry, AddBackslash(Target) + Names[Index], True) then Exit;
  end;
  if HasPreferences then
  begin
    if not Exec(ExpandConstant('{sys}\reg.exe'),
      'export "HKCU\' + PreferencesKey + '" "' + AddBackslash(Target) + 'preferences.reg" /y',
      '', SW_HIDE, ewWaitUntilTerminated, Code) or (Code <> 0) then Exit;
  end;
  Log('Saved an upgrade backup of local history and preferences.');
  BackupCreated := True;
  Result := True;
end;

function ReadBe32(Buffer: AnsiString; Start: Integer): Cardinal;
begin
  Result := (Cardinal(Ord(Buffer[Start])) shl 24) or (Cardinal(Ord(Buffer[Start + 1])) shl 16) or
    (Cardinal(Ord(Buffer[Start + 2])) shl 8) or Cardinal(Ord(Buffer[Start + 3]));
end;

function HistoryVersionFromHeader(Header: AnsiString; var Version: Cardinal): Boolean;
begin
  Result := Copy(Header, 1, 16) = 'SQLite format 3' + #0;
  if Result then Version := ReadBe32(Header, 61);
end;

function ReadWalVersion(Path: String; var Version: Cardinal): Boolean;
var
  Wal: TFileStream;
  Header, Frame, PageHeader: AnsiString;
  Size, Position: Int64;
  PageSize, Format, PendingVersion: Cardinal;
begin
  Result := False;
  Wal := TFileStream.Create(Path, fmOpenRead or fmShareDenyWrite);
  try
    Size := Wal.Seek(0, soFromEnd);
    if Size = 0 then
    begin
      Result := True;
      Exit;
    end;
    if Size < 32 then Exit;
    Wal.Seek(0, soFromBeginning);
    SetLength(Header, 32);
    Wal.ReadBuffer(Header, 32);
    Format := ReadBe32(Header, 1);
    PageSize := ReadBe32(Header, 9);
    if ((Format <> $377F0682) and (Format <> $377F0683)) or
      (PageSize < 512) or (PageSize > 65536) or ((PageSize and (PageSize - 1)) <> 0) then Exit;

    PendingVersion := Version;
    Position := 32;
    SetLength(Frame, 24);
    SetLength(PageHeader, 100);
    { A page-one frame becomes authoritative only after a frame commits its transaction. }
    while Position + 24 + PageSize <= Size do
    begin
      Wal.Seek(Position, soFromBeginning);
      Wal.ReadBuffer(Frame, 24);
      if Copy(Frame, 9, 8) <> Copy(Header, 17, 8) then Break;
      if ReadBe32(Frame, 1) = 1 then
      begin
        Wal.ReadBuffer(PageHeader, 100);
        if not HistoryVersionFromHeader(PageHeader, PendingVersion) then Exit;
      end;
      if ReadBe32(Frame, 5) <> 0 then Version := PendingVersion;
      Position := Position + 24 + PageSize;
    end;
    Result := True;
  finally
    Wal.Free();
  end;
end;

function HistorySchema(Path: String; var Version: Cardinal): Boolean;
var
  Database: TFileStream;
  Header: AnsiString;
begin
  Result := False;
  Version := 0;
  if not FileExists(Path) then
  begin
    Result := True;
    Exit;
  end;
  try
    Database := TFileStream.Create(Path, fmOpenRead or fmShareDenyWrite);
    try
      SetLength(Header, 100);
      Database.ReadBuffer(Header, 100);
      if not HistoryVersionFromHeader(Header, Version) then Exit;
    finally
      Database.Free();
    end;
    Result := (Version > CompatibleHistorySchema) or not FileExists(Path + '-wal') or
      ReadWalVersion(Path + '-wal', Version);
  except
    Log('Could not inspect the local SQLite history files.');
  end;
end;

procedure SplitVersion(Version: String; var Core, Prerelease: String);
var
  Delimiter: Integer;
begin
  Delimiter := Pos('+', Version);
  if Delimiter > 0 then Delete(Version, Delimiter, Length(Version));
  Core := Version;
  Prerelease := '';
  Delimiter := Pos('-', Version);
  if Delimiter = 0 then Exit;
  Core := Copy(Version, 1, Delimiter - 1);
  Prerelease := Copy(Version, Delimiter + 1, Length(Version));
end;

function TakePrereleasePart(var Version: String): String;
var
  Delimiter: Integer;
begin
  Delimiter := Pos('.', Version);
  if Delimiter = 0 then Delimiter := Length(Version) + 1;
  Result := Copy(Version, 1, Delimiter - 1);
  Delete(Version, 1, Delimiter);
end;

function NumericIdentifier(Value: String): Boolean;
var
  Index: Integer;
begin
  Result := False;
  if Value = '' then Exit;
  for Index := 1 to Length(Value) do
    if (Value[Index] < '0') or (Value[Index] > '9') then Exit;
  Result := True;
end;

function CompareIdentifiers(Left, Right: String): Integer;
var
  LeftNumeric, RightNumeric: Boolean;
  Index, Common: Integer;
begin
  LeftNumeric := NumericIdentifier(Left);
  RightNumeric := NumericIdentifier(Right);
  if LeftNumeric <> RightNumeric then
  begin
    if LeftNumeric then Result := -1 else Result := 1;
    Exit;
  end;
  if LeftNumeric and (Length(Left) <> Length(Right)) then
  begin
    Result := Length(Left) - Length(Right);
    Exit;
  end;
  Common := Length(Left);
  if Length(Right) < Common then Common := Length(Right);
  for Index := 1 to Common do
  begin
    Result := Ord(Left[Index]) - Ord(Right[Index]);
    if Result <> 0 then Exit;
  end;
  Result := Length(Left) - Length(Right);
end;

function ComparePrerelease(Left, Right: String): Integer;
var
  LeftPart, RightPart: String;
begin
  Result := 0;
  if Left = Right then Exit;
  if (Left = '') or (Right = '') then
  begin
    if Left = '' then Result := 1 else Result := -1;
    Exit;
  end;
  while (Left <> '') and (Right <> '') do
  begin
    LeftPart := TakePrereleasePart(Left);
    RightPart := TakePrereleasePart(Right);
    Result := CompareIdentifiers(LeftPart, RightPart);
    if Result <> 0 then Exit;
  end;
  if Left <> '' then Result := 1;
  if Right <> '' then Result := -1;
end;

function InstalledVersionIsNewer: Boolean;
var
  Installed, InstalledCore, ThisCore, InstalledPrerelease, ThisPrerelease: String;
  InstalledVersion, ThisVersion: Int64;
  CoreOrder: Integer;
begin
  Result := False;
  if not RegQueryStringValue(HKCU64, UninstallKey, 'DisplayVersion', Installed) then Exit;
  SplitVersion(Installed, InstalledCore, InstalledPrerelease);
  SplitVersion('{#AppVersion}', ThisCore, ThisPrerelease);
  if not StrToVersion(InstalledCore, InstalledVersion) or not StrToVersion(ThisCore, ThisVersion) then
  begin
    Log('The previous installer version was not recognized.');
    Exit;
  end;
  CoreOrder := ComparePackedVersion(InstalledVersion, ThisVersion);
  Result := (CoreOrder > 0) or ((CoreOrder = 0) and (ComparePrerelease(InstalledPrerelease, ThisPrerelease) > 0));
end;

function CurrentShortcutTarget: String;
var
  Shell, Shortcut: Variant;
begin
  Result := '';
  if not FileExists(StartMenuShortcut) then Exit;
  try
    Shell := CreateOleObject('WScript.Shell');
    Shortcut := Shell.CreateShortcut(StartMenuShortcut);
    Result := Shortcut.TargetPath;
  except
    Log('Could not read the prior Start menu shortcut; payload cleanup will be skipped.');
  end;
end;

procedure SavePreviousRegistration;
begin
  HadPreviousVersion := RegQueryStringValue(HKCU64, UninstallKey, 'DisplayVersion', PreviousVersion);
  HadPreviousIcon := RegQueryStringValue(HKCU64, UninstallKey, 'DisplayIcon', PreviousIcon);
  PreviousShortcut := CurrentShortcutTarget;
end;

procedure RestorePreviousRegistration;
begin
  if HadPreviousVersion then
    if not RegWriteStringValue(HKCU64, UninstallKey, 'DisplayVersion', PreviousVersion) then
      Log('Could not restore the previous Installed Apps display version.');
  if HadPreviousIcon then
    if not RegWriteStringValue(HKCU64, UninstallKey, 'DisplayIcon', PreviousIcon) then
      Log('Could not restore the previous Installed Apps icon.');
end;

procedure RememberInstalledFile;
var
  Path, Prefix: String;
  N: Integer;
begin
  if RememberFailed then Exit;
  Path := CurrentFileName;
  if Copy(Path, 1, 4) = '\\?\' then Delete(Path, 1, 4);
  Prefix := AddBackslash(PayloadDirectory(''));
  if Copy(Path, 1, Length(DestinationConstant)) = DestinationConstant then
    Path := Prefix + Copy(Path, Length(DestinationConstant) + 1, Length(Path));
  if (CompareText(Copy(Path, 1, Length(Prefix)), Prefix) <> 0) or not PlainLocalPath(Path) then
  begin
    RememberFailed := True;
    Log('An installed file did not match the reserved payload directory; retention inventory will not be written.');
    Exit;
  end;
  if GetArrayLength(InstalledFiles) = 0 then
  begin
    SetArrayLength(InstalledFiles, 1);
    InstalledFiles[0] := SlotName;
  end;
  N := GetArrayLength(InstalledFiles);
  SetArrayLength(InstalledFiles, N + 1);
  InstalledFiles[N] := Copy(Path, Length(Prefix) + 1, Length(Path));
end;

function ReadSlotManifest(Folder, Name: String; var Files: TArrayOfString): Boolean;
var
  Manifest, Path: String;
  Size: Int64;
  I: Integer;
  HasExecutable: Boolean;
begin
  Result := False;
  Manifest := AddBackslash(Folder) + SlotManifest;
  if not PlainLocalPath(Manifest) or not FileSize64(Manifest, Size) or (Size > 524288) or
      not LoadStringsFromFile(Manifest, Files) then Exit;
  if (GetArrayLength(Files) < 2) or (GetArrayLength(Files) > 4096) or
      (CompareText(Files[0], Name) <> 0) then Exit;
  HasExecutable := False;
  for I := 1 to GetArrayLength(Files) - 1 do
  begin
    Path := AddBackslash(Folder) + Files[I];
    if (Files[I] = '') or (CompareText(Files[I], SlotManifest) = 0) or not PlainLocalPath(Path) then Exit;
    if CompareText(Files[I], AppExe) = 0 then HasExecutable := True;
  end;
  Result := HasExecutable;
end;

procedure RemoveEmptyPayloadParents(Path, Folder: String);
begin
  while Length(Path) > Length(Folder) do
  begin
    if not PlainLocalPath(Path) or not RemoveDir(Path) then Exit;
    Path := ExtractFileDir(Path);
  end;
end;

procedure RetirePayload(Folder, Name: String);
var
  Files: TArrayOfString;
  Exe, Path: String;
  I: Integer;
  Complete: Boolean;
begin
  Exe := AddBackslash(Folder) + AppExe;
  if (CompareText(Exe, PreviousShortcut) = 0) or (CompareText(Exe, PreviousIcon) = 0) or
      (CompareText(Exe, StoppedExecutable) = 0) or (CompareText(Exe, OwnedStartupExecutable) = 0) or
      not ReadSlotManifest(Folder, Name, Files) then Exit;

  { Delete the executable first. Windows refuses while a process is mapped from it. }
  if FileExists(Exe) and not DeleteFile(Exe) then Exit;
  Complete := True;
  for I := GetArrayLength(Files) - 1 downto 1 do
  begin
    Path := AddBackslash(Folder) + Files[I];
    if not PlainLocalPath(Path) or (FileExists(Path) and not DeleteFile(Path)) then
      Complete := False
    else RemoveEmptyPayloadParents(ExtractFileDir(Path), Folder);
  end;
  if Complete then
  begin
    if PlainLocalPath(AddBackslash(Folder) + SlotManifest) then
      DeleteFile(AddBackslash(Folder) + SlotManifest);
    RemoveDir(Folder);
    Log('Retired files from an older activated application payload.');
  end;
end;

procedure KeepRollbackPayloads;
var
  Root: String;
  Search: TFindRec;
begin
  if RememberFailed or (GetArrayLength(InstalledFiles) < 2) then Exit;
  Root := ExpandConstant('{app}\Versions');
  if not PlainLocalPath(Root) or not SaveStringsToUTF8File(
      AddBackslash(PayloadDirectory('')) + SlotManifest, InstalledFiles, False) then
  begin
    Log('Could not save the application payload inventory; no payloads will be retired.');
    Exit;
  end;
  { If the previous shortcut cannot be resolved, keep all candidates. }
  if (PreviousShortcut = '') or not FindFirst(AddBackslash(Root) + '*', Search) then Exit;
  try
    repeat
      if (Search.Name <> '.') and (Search.Name <> '..') and
          (CompareText(Search.Name, SlotName) <> 0) and
          ((Search.Attributes and (FILE_ATTRIBUTE_DIRECTORY or ReparsePoint)) = FILE_ATTRIBUTE_DIRECTORY) then
        RetirePayload(AddBackslash(Root) + Search.Name, Search.Name);
    until not FindNext(Search);
  finally
    FindClose(Search);
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Version: Cardinal;
begin
  Result := '';
  if not SafeInstallPaths or DirExists(PayloadDirectory('')) then
  begin
    Result := CustomMessage('UnsafeInstallPath');
    Exit;
  end;
  Log('Checking the installed monitor version.');
  if InstalledVersionIsNewer then
  begin
    Result := CustomMessage('NewerVersionInstalled');
    Exit;
  end;
  Log('Closing the monitor before changing files.');
  if not StopMonitor then
  begin
    Result := StopMessage;
    Exit;
  end;
  SavePreviousRegistration;
  Log('Checking the local quota history format.');
  if not HistorySchema(AddBackslash(DataDirectory) + 'quota-history.sqlite3', Version) then
  begin
    Result := CustomMessage('CannotReadHistory');
    Exit;
  end;
  if Version > CompatibleHistorySchema then
  begin
    Result := CustomMessage('NewerHistoryFormat');
    Exit;
  end;
  PayloadDirectory('');
  if not BackUpLocalData then
    Result := CustomMessage('BackupFailed');
end;

function ActivatePayload: Boolean;
var
  Shortcut, StagingLink, NewExecutable: String;
begin
  Result := False;
  NewExecutable := PayloadExecutable('');
  if not InstallExecutable(NewExecutable) then Exit;
  Shortcut := StartMenuShortcut;
  StagingLink := ChangeFileExt(Shortcut, '.' + SlotName + '.lnk');
  try
    CreateShellLink(StagingLink, 'Kesila Codex Monitor', NewExecutable, '', ExtractFileDir(NewExecutable), NewExecutable, 0, SW_SHOWNORMAL);
    Result := WinMoveFile(StagingLink, Shortcut, 9);
  except
    Log('Setup could not create the Start menu shortcut.');
  end;
  if not Result then DeleteFile(StagingLink);
end;

procedure ConfigureStartup;
var
  Preference: String;
  Code: Integer;
begin
  Preference := '';
  if WizardIsTaskSelected('startup') then Preference := 'on';
  if WizardIsTaskSelected('nostartup') then Preference := 'off';
  if Preference <> '' then
  begin
    if not Exec(PayloadExecutable(''), '--set-startup=' + Preference, PayloadDirectory(''),
      SW_HIDE, ewWaitUntilTerminated, Code) or (Code <> 0) then
    begin
      Log('Could not save the selected Windows startup preference.');
      if not WizardSilent then
        MsgBox(CustomMessage('StartupChangeFailed'), mbError, MB_OK);
    end;
  end
  else if (OwnedStartupExecutable <> '') and not RegWriteStringValue(HKCU, StartupKey, StartupName,
    '"' + PayloadExecutable('') + '" --startup') then
    Log('Could not redirect the existing Windows startup command; kept the prior command.');
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep <> ssPostInstall then Exit;
  ActivePayload := ActivatePayload;
  if not ActivePayload then
  begin
    ActivationFailed := True;
    RestorePreviousRegistration;
    Log('Could not activate the newly installed payload; the prior shortcut remains in place.');
    if not WizardSilent then
      MsgBox(CustomMessage('ActivationFailed'), mbError, MB_OK);
    Exit;
  end;
  ConfigureStartup;
  try
    KeepRollbackPayloads;
  except
    Log('Could not complete optional application payload cleanup.');
  end;
  ReleaseGuard;
  if StoppedExecutable <> '' then Restarted := StartMonitor(PayloadExecutable(''));
end;

function OfferLaunch: Boolean;
begin
  Result := ActivePayload and not Restarted;
end;

function GetCustomSetupExitCode: Integer;
begin
  if ActivationFailed then Result := 8 else Result := 0;
end;

procedure DeinitializeSetup;
begin
  if ActivePayload then ReleaseGuard else RestoreStoppedMonitor;
end;

function InitializeUninstall: Boolean;
begin
  Result := StopMonitor;
  if not Result then
  begin
    Log(StopMessage);
    if not UninstallSilent then MsgBox(StopMessage, mbError, MB_OK);
  end;
end;

procedure RemoveBackups;
var
  Search: TFindRec;
  Folder: String;
begin
  if not PlainLocalPath(BackupRoot) or not FindFirst(AddBackslash(BackupRoot) + 'upgrade-*', Search) then Exit;
  try
    repeat
      if (Search.Attributes and (FILE_ATTRIBUTE_DIRECTORY or ReparsePoint)) = FILE_ATTRIBUTE_DIRECTORY then
      begin
        Folder := AddBackslash(BackupRoot) + Search.Name;
        if PlainLocalPath(Folder) then
        begin
          DeleteFile(Folder + '\quota-history.sqlite3');
          DeleteFile(Folder + '\quota-history.sqlite3-wal');
          DeleteFile(Folder + '\quota-history.sqlite3-shm');
          DeleteFile(Folder + '\quota-history.sqlite3-journal');
          DeleteFile(Folder + '\preferences.reg');
          RemoveDir(Folder);
        end;
      end;
    until not FindNext(Search);
  finally
    FindClose(Search);
  end;
  RemoveDir(BackupRoot);
end;

procedure DeleteProductData;
var
  Folder: String;
begin
  Folder := AddBackslash(DataDirectory);
  if not PlainLocalPath(DataDirectory) then
  begin
    Log('Skipped local data deletion because its path could not be verified.');
    Exit;
  end;
  DeleteFile(Folder + 'quota-history.sqlite3');
  DeleteFile(Folder + 'quota-history.sqlite3-wal');
  DeleteFile(Folder + 'quota-history.sqlite3-shm');
  DeleteFile(Folder + 'quota-history.sqlite3-journal');
  DeleteFile(Folder + 'monitor.jsonl');
  DeleteFile(Folder + 'monitor.previous.jsonl');
  RemoveBackups;
  RemoveDir(DataDirectory);
  RegDeleteKeyIncludingSubkeys(HKCU, PreferencesKey);
end;

procedure RemovePayloadManifests;
var
  Root, Folder: String;
  Search: TFindRec;
  Files: TArrayOfString;
begin
  Root := ExpandConstant('{app}\Versions');
  if not PlainLocalPath(Root) or not FindFirst(AddBackslash(Root) + '*', Search) then Exit;
  try
    repeat
      if (Search.Name <> '.') and (Search.Name <> '..') and
          ((Search.Attributes and (FILE_ATTRIBUTE_DIRECTORY or ReparsePoint)) = FILE_ATTRIBUTE_DIRECTORY) then
      begin
        Folder := AddBackslash(Root) + Search.Name;
        if ReadSlotManifest(Folder, Search.Name, Files) then
        begin
          DeleteFile(AddBackslash(Folder) + SlotManifest);
          RemoveDir(Folder);
        end;
      end;
    until not FindNext(Search);
  finally
    FindClose(Search);
  end;
  RemoveDir(Root);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  InstalledPrefix, RunExecutable: String;
begin
  if CurUninstallStep = usUninstall then
  begin
    RemoveLocalData := not UninstallSilent and (SuppressibleMsgBox(
      CustomMessage('DeleteLocalData'),
      mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES);
  end;
  if CurUninstallStep <> usPostUninstall then Exit;

  InstalledPrefix := AddBackslash(ExpandConstant('{app}'));
  RunExecutable := OwnedStartupExecutable;
  if CompareText(Copy(RunExecutable, 1, Length(InstalledPrefix)), InstalledPrefix) = 0 then
    RegDeleteValue(HKCU, StartupKey, StartupName);
  DeleteFile(StartMenuShortcut);
  if RemoveLocalData then DeleteProductData;
  RemovePayloadManifests;
  UninstallFinished := True;
end;

procedure DeinitializeUninstall;
begin
  if UninstallFinished then ReleaseGuard else RestoreStoppedMonitor;
end;
