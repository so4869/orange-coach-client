using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using OrangeCoach.Core;
using OrangeCoach.Core.Api;
using OrangeCoach.Core.Capture;
using OrangeCoach.Core.Chat;
using OrangeCoach.Core.Live;
using OrangeCoach.Core.Settings;

namespace OrangeCoach.Client;

/// <summary>
/// 창 하나로 된 client. 모든 server 호출과 캡처는 버튼을 눌렀을 때만 일어난다.
/// timer, 전역 단축키, overlay, 항상 위 표시는 쓰지 않는다.
/// </summary>
internal sealed class MainForm : Form
{
    private const int DefaultDailyLimit = 1000;

    private readonly TextBox _serverUrl = new() { Anchor = AnchorStyles.Left | AnchorStyles.Right };
    private readonly CheckBox _ignoreCert = new() { Text = "SSL 인증서 검증 무시", AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly Label _certWarning = new()
    {
        Text = "경고: SSL 인증서를 검증하지 않습니다. 신뢰하는 server에만 사용해 주세요.",
        AutoSize = true,
        ForeColor = Color.Firebrick,
        Visible = false,
        Margin = new Padding(3, 0, 3, 6),
    };

    private readonly TextBox _username = new() { Width = 150 };
    private readonly TextBox _password = new() { Width = 150, UseSystemPasswordChar = true };
    private readonly Button _login = NewButton("로그인");
    private readonly Button _logout = NewButton("로그아웃");
    private readonly Label _loginState = NewLabel("로그인하지 않았습니다.");

    private readonly TextBox _riotName = new() { Width = 150 };
    private readonly TextBox _riotTag = new() { Width = 70 };
    private readonly TextBox _region = new() { Width = 50, Text = "KR" };
    private readonly ComboBox _model = new() { Width = 110, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Button _saveSettings = NewButton("설정 저장");
    private readonly Button _refreshProfile = NewButton("전적 갱신");
    private readonly Label _profileState = NewLabel("");

    private readonly ComboBox _monitor = new() { Width = 220, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Button _newGame = NewButton("새 게임");
    private readonly Button _champSelect = NewButton("챔피언 선택 분석");
    private readonly Button _inGame = NewButton("게임 중 추천");
    private readonly Label _gameState = NewLabel("");

    private readonly TextBox _log = new()
    {
        Multiline = true,
        ReadOnly = true,
        WordWrap = true,
        ScrollBars = ScrollBars.Vertical,
        Dock = DockStyle.Fill,
        BackColor = SystemColors.Window,
        Font = new Font("Malgun Gothic", 10F),
    };

    private readonly Button _attachScreen = NewButton("화면 첨부");
    private readonly Button _attachLive = NewButton("게임 상황 첨부");
    private readonly Label _imageAttached = NewLabel("");
    private readonly Button _cancelImage = NewButton("취소");
    private readonly Label _liveAttached = NewLabel("");
    private readonly Button _cancelLive = NewButton("취소");

    private readonly TextBox _input = new()
    {
        Multiline = true,
        AcceptsReturn = true,
        ScrollBars = ScrollBars.Vertical,
        Dock = DockStyle.Fill,
        // AutoSize가 켜져 있으면 줄 높이가 한 줄로 줄어든다.
        AutoSize = false,
        Height = 64,
        MinimumSize = new Size(0, 64),
        MaxLength = 4000,
        AllowDrop = true,
        PlaceholderText = "질문이나 메모를 입력해 주세요. Enter로 보내고 Shift+Enter로 줄을 바꿉니다. 이미지는 Ctrl+V로 붙여 넣습니다.",
    };
    private readonly Button _send = NewButton("보내기");
    private readonly Button _stop = NewButton("중지");

    private readonly ToolStripStatusLabel _status = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ToolStripStatusLabel _usage = new();

    private readonly SettingsStore _store = new(SettingsStore.DefaultPath());
    private readonly LiveDataClient _live = new();
    // 다음 메시지에 붙일 첨부. 첨부 버튼을 눌렀을 때만 채워진다.
    private readonly ChatDraft _draft = new();
    private readonly OwnFormWindow _ownWindow;

    private CoachApiClient? _api;
    private long? _gameId;
    private CancellationTokenSource? _cts;
    private bool _busy;
    private bool _logAtLineStart = true;
    private DateTime _imageAttachedAt;

    public MainForm()
    {
        Text = "orange-coach";
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(960, 720);
        MinimumSize = new Size(900, 560);
        // 게임 화면 위에 뜨지 않도록 항상 위 표시는 쓰지 않는다.
        TopMost = false;
        _ownWindow = new OwnFormWindow(this);

        BuildLayout();
        WireEvents();
        LoadLocalSettings();
        SetUsage(null, DefaultDailyLimit);
        SetStatus("server URL과 계정을 입력하고 로그인해 주세요.");
        UpdateAttachmentState();
        UpdateUiState();
    }

    // ---- 화면 구성 ----

    private static Button NewButton(string text) => new()
    {
        Text = text,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Padding = new Padding(8, 2, 8, 2),
        Anchor = AnchorStyles.Left,
    };

    // Anchor에 위아래가 없으면 줄 안에서 세로 가운데에 놓인다.
    private static Label NewLabel(string text) => new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left };

    private static FlowLayoutPanel NewRow(params Control[] controls)
    {
        var row = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            WrapContents = true,
            Margin = new Padding(0, 0, 0, 4),
        };
        foreach (var control in controls)
        {
            if (control is TextBox or ComboBox)
            {
                control.Anchor = AnchorStyles.Left;
            }
            row.Controls.Add(control);
        }
        return row;
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            Padding = new Padding(8),
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        var serverRow = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            Margin = new Padding(0, 0, 0, 4),
        };
        serverRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        serverRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        serverRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        serverRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        serverRow.Controls.Add(NewLabel("server URL"), 0, 0);
        serverRow.Controls.Add(_serverUrl, 1, 0);
        serverRow.Controls.Add(_ignoreCert, 2, 0);

        var accountRow = NewRow(
            NewLabel("사용자 이름"), _username,
            NewLabel("비밀번호"), _password,
            _login, _logout, _loginState);

        _model.Items.AddRange(ModelOption.All.Cast<object>().ToArray());
        _model.SelectedIndex = 0;
        var settingsRow = NewRow(
            NewLabel("Riot ID"), _riotName,
            NewLabel("#"), _riotTag,
            NewLabel("지역"), _region,
            NewLabel("모델"), _model,
            _saveSettings, _refreshProfile, _profileState);

        var actionRow = NewRow(
            NewLabel("모니터"), _monitor,
            _newGame, _champSelect, _inGame, _gameState);

        var attachRow = NewRow(
            _attachScreen, _attachLive,
            _imageAttached, _cancelImage,
            _liveAttached, _cancelLive);

        var inputButtons = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Margin = new Padding(0),
        };
        inputButtons.Controls.Add(_send);
        inputButtons.Controls.Add(_stop);

        var inputRow = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            Margin = new Padding(0),
        };
        inputRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        inputRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        inputRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        inputRow.Controls.Add(_input, 0, 0);
        inputRow.Controls.Add(inputButtons, 1, 0);

        // 위쪽은 설정과 버튼, 아래쪽은 대화 화면이다. 대화 기록만 남는 높이를 모두 쓴다.
        var rows = new (Control Control, bool Fill)[]
        {
            (serverRow, false),
            (_certWarning, false),
            (accountRow, false),
            (settingsRow, false),
            (actionRow, false),
            (NewLabel("대화"), false),
            (_log, true),
            (attachRow, false),
            (inputRow, false),
        };
        foreach (var (control, fill) in rows)
        {
            root.RowStyles.Add(fill ? new RowStyle(SizeType.Percent, 100F) : new RowStyle(SizeType.AutoSize));
            root.Controls.Add(control);
        }

        var statusStrip = new StatusStrip { ShowItemToolTips = false };
        statusStrip.Items.Add(_status);
        statusStrip.Items.Add(_usage);

        Controls.Add(root);
        Controls.Add(statusStrip);
    }

    private void WireEvents()
    {
        _ignoreCert.CheckedChanged += (_, _) => _certWarning.Visible = _ignoreCert.Checked;
        _login.Click += async (_, _) => await RunAsync(LoginAsync);
        _logout.Click += (_, _) => Logout("로그아웃했습니다.");
        _password.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter && _login.Enabled)
            {
                e.SuppressKeyPress = true;
                await RunAsync(LoginAsync);
            }
        };
        _saveSettings.Click += async (_, _) => await RunAsync(SaveSettingsAsync);
        _refreshProfile.Click += async (_, _) => await RunAsync(RefreshProfileAsync);
        _newGame.Click += async (_, _) => await RunAsync(NewGameAsync);
        _champSelect.Click += async (_, _) => await RunAsync(ChampSelectAsync);
        _inGame.Click += async (_, _) => await RunAsync(InGameAsync);
        _send.Click += async (_, _) => await RunAsync(SendChatAsync);
        // 입력 상자 안에서만 처리한다. Enter는 보내기, Shift+Enter는 줄바꿈, Ctrl+V는 이미지 첨부나 글자 붙여넣기이다.
        _input.KeyDown += async (_, e) =>
        {
            if (IsPasteKey(e))
            {
                // 이미지를 첨부했으면 기본 붙여넣기를 막는다. 글자는 평소처럼 붙여 넣는다.
                if (TryAttachFromClipboard())
                {
                    e.SuppressKeyPress = true;
                }
                return;
            }
            if (e.KeyCode == Keys.Enter && !e.Shift && !e.Control && !e.Alt)
            {
                e.SuppressKeyPress = true;
                if (_send.Enabled)
                {
                    await RunAsync(SendChatAsync);
                }
            }
        };
        _input.DragEnter += (_, e) =>
            e.Effect = DroppedImageFile(e.Data) is null ? DragDropEffects.None : DragDropEffects.Copy;
        _input.DragDrop += (_, e) =>
        {
            if (DroppedImageFile(e.Data) is { } path)
            {
                AttachPastedFile(path);
            }
        };
        _attachScreen.Click += async (_, _) => await RunAsync(AttachScreenAsync);
        _attachLive.Click += async (_, _) => await RunAsync(AttachLiveDataAsync);
        _cancelImage.Click += (_, _) =>
        {
            _draft.RemoveImage();
            UpdateAttachmentState();
            SetStatus("이미지 첨부를 취소했습니다.");
        };
        _cancelLive.Click += (_, _) =>
        {
            _draft.RemoveLiveData();
            UpdateAttachmentState();
            SetStatus("게임 상황 첨부를 취소했습니다.");
        };
        _stop.Click += (_, _) => _cts?.Cancel();
        // 모니터 구성이 바뀌었을 수 있으니 목록을 펼칠 때 다시 읽는다.
        _monitor.DropDown += (_, _) => ReloadMonitors(_monitor.SelectedIndex);
        FormClosing += (_, _) =>
        {
            _cts?.Cancel();
            SaveLocalSettings();
        };
        FormClosed += (_, _) =>
        {
            _api?.Dispose();
            _live.Dispose();
        };
    }

    // ---- 상태 표시 ----

    private void UpdateUiState()
    {
        var loggedIn = _api is not null;
        var idle = !_busy;

        // 로그인한 동안에는 token이 다른 주소로 가지 않도록 server 설정을 잠근다.
        _serverUrl.Enabled = !loggedIn && idle;
        _ignoreCert.Enabled = !loggedIn && idle;
        _username.Enabled = !loggedIn && idle;
        _password.Enabled = !loggedIn && idle;
        _login.Enabled = !loggedIn && idle;
        _logout.Enabled = loggedIn && idle;

        foreach (var control in new Control[]
                 {
                     _riotName, _riotTag, _region, _model, _saveSettings, _refreshProfile,
                     _newGame, _champSelect, _inGame,
                     _send, _attachScreen, _attachLive, _cancelImage, _cancelLive,
                 })
        {
            control.Enabled = loggedIn && idle;
        }
        _monitor.Enabled = idle;
        _stop.Enabled = _busy;
    }

    private void SetStatus(string message) => _status.Text = message;

    private void SetUsage(int? used, int limit) =>
        _usage.Text = $"오늘 사용량 {(used is null ? "-" : used.Value.ToString(CultureInfo.InvariantCulture))}/{limit}";

    private void SetGame(long? gameId)
    {
        _gameId = gameId;
        _gameState.Text = gameId is null ? "" : $"게임 번호 {gameId}";
    }

    private void ApplyUser(User user)
    {
        _loginState.Text = $"{user.Username} 로그인 중";
        _riotName.Text = user.RiotGameName ?? "";
        _riotTag.Text = user.RiotTagLine ?? "";
        _region.Text = string.IsNullOrWhiteSpace(user.Region) ? "KR" : user.Region;
        var index = ModelOption.All.ToList().FindIndex(m => m.Id == user.Model);
        _model.SelectedIndex = index < 0 ? 0 : index;
        _profileState.Text = user.ProfileUpdatedAt is null ? "전적 없음" : $"전적 갱신 시각 {FormatTime(user.ProfileUpdatedAt)}";
    }

    private static string FormatTime(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "";
        }
        return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time)
            ? time.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
            : value;
    }

    // ---- 대화 기록 ----

    private void AppendLog(string text)
    {
        if (text.Length == 0)
        {
            return;
        }
        _log.AppendText(TextNormalizer.ToWindowsNewlines(text));
        _logAtLineStart = text.EndsWith('\n');
    }

    /// <summary>말한 쪽을 적고 새 항목을 시작한다. 앞 항목과는 빈 줄로 띄운다.</summary>
    private void BeginLogEntry(string speaker)
    {
        if (_log.TextLength > 0)
        {
            AppendLog(_logAtLineStart ? "\n" : "\n\n");
        }
        AppendLog(speaker + "\n");
    }

    /// <summary>지금 항목 안에 한 줄을 덧붙인다. (오류, 중지 안내)</summary>
    private void AppendLogLine(string line)
    {
        if (!_logAtLineStart)
        {
            AppendLog("\n");
        }
        AppendLog(line + "\n");
    }

    private void LogUser(string body)
    {
        BeginLogEntry($"나 {DateTime.Now:HH:mm}");
        AppendLog(body + "\n");
    }

    private void ClearLog()
    {
        _log.Clear();
        _logAtLineStart = true;
    }

    private void UpdateAttachmentState()
    {
        // 어디서 온 이미지인지 함께 보여 준다.
        if (_draft.Image is { } image)
        {
            var label = image.Source == DraftImageSource.Pasted ? "붙여 넣은 이미지 첨부됨" : "화면 첨부됨";
            _imageAttached.Text = $"{label} {_imageAttachedAt:HH:mm}";
        }
        _imageAttached.Visible = _draft.HasImage;
        _cancelImage.Visible = _draft.HasImage;
        _liveAttached.Visible = _draft.HasLiveData;
        _cancelLive.Visible = _draft.HasLiveData;
    }

    // ---- 설정 파일 (비밀번호와 token은 저장하지 않는다) ----

    private void LoadLocalSettings()
    {
        var settings = _store.Load();
        var defaultUrl = BuildInfo.DefaultServerUrl(typeof(MainForm).Assembly);
        _serverUrl.Text = settings.ServerUrl.Length > 0 ? settings.ServerUrl : defaultUrl;
        _ignoreCert.Checked = settings.IgnoreCertificateErrors;
        _certWarning.Visible = _ignoreCert.Checked;
        _username.Text = settings.Username;
        ReloadMonitors(settings.MonitorIndex ?? -1);
    }

    private void SaveLocalSettings()
    {
        try
        {
            _store.Save(new AppSettings
            {
                ServerUrl = _serverUrl.Text,
                IgnoreCertificateErrors = _ignoreCert.Checked,
                Username = _username.Text,
                MonitorIndex = _monitor.SelectedIndex >= 0 ? _monitor.SelectedIndex : null,
            });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // 저장하지 못해도 계속 쓸 수 있다.
        }
    }

    /// <summary>모니터 목록을 다시 읽는다. preferredIndex가 범위를 벗어나면 주 모니터를 고른다.</summary>
    private void ReloadMonitors(int preferredIndex)
    {
        var screens = Screen.AllScreens;
        _monitor.BeginUpdate();
        _monitor.Items.Clear();
        for (var i = 0; i < screens.Length; i++)
        {
            var bounds = screens[i].Bounds;
            var primary = screens[i].Primary ? " (주 모니터)" : "";
            _monitor.Items.Add($"{i + 1}번 {bounds.Width}x{bounds.Height}{primary}");
        }
        _monitor.EndUpdate();
        if (screens.Length == 0)
        {
            return;
        }
        var index = preferredIndex >= 0 && preferredIndex < screens.Length
            ? preferredIndex
            : Math.Max(0, Array.FindIndex(screens, s => s.Primary));
        _monitor.SelectedIndex = index;
    }

    // ---- 요청 실행 ----

    /// <summary>버튼 하나의 작업을 실행한다. 실행 중에는 다른 버튼을 막고 "중지"로 취소할 수 있게 한다.</summary>
    private async Task RunAsync(Func<CancellationToken, Task> work)
    {
        if (_busy)
        {
            return;
        }
        _busy = true;
        var cts = new CancellationTokenSource();
        _cts = cts;
        UpdateUiState();
        try
        {
            await work(cts.Token);
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed)
            {
                SetStatus("중지했습니다.");
            }
        }
        catch (ApiException e)
        {
            if (!IsDisposed)
            {
                if (e.Kind == ApiErrorKind.Unauthorized && _api is not null)
                {
                    Logout(e.Message);
                }
                else
                {
                    SetStatus(e.Message);
                }
            }
        }
        catch (Exception e)
        {
            // 버튼 작업의 마지막 방어선. 예상하지 못한 오류로 창이 닫히지 않게 한다.
            if (!IsDisposed)
            {
                SetStatus($"오류가 발생했습니다. {e.Message}");
            }
        }
        finally
        {
            _cts = null;
            cts.Dispose();
            _busy = false;
            if (!IsDisposed)
            {
                UpdateUiState();
            }
        }
    }

    private CoachApiClient RequireApi() =>
        _api ?? throw new ApiException(ApiErrorKind.Unauthorized, "로그인이 필요합니다.");

    private async Task LoginAsync(CancellationToken ct)
    {
        if (!ServerUrl.TryNormalize(_serverUrl.Text, out var baseUri, out var error) || baseUri is null)
        {
            SetStatus(error);
            return;
        }
        var username = _username.Text.Trim();
        var password = _password.Text;
        if (username.Length == 0 || password.Length == 0)
        {
            SetStatus("사용자 이름과 비밀번호를 입력해 주세요.");
            return;
        }

        SetStatus("로그인하는 중입니다.");
        var api = new CoachApiClient(baseUri, ServerHttp.Create(_ignoreCert.Checked));
        try
        {
            var user = await api.LoginAsync(username, password, ct);
            _api = api;
            _password.Clear();
            _serverUrl.Text = ServerUrl.ToText(baseUri);
            _username.Text = username;
            ApplyUser(user);
            SetGame(null);
            SaveLocalSettings();
            UpdateUiState();
            SetStatus("로그인했습니다.");
        }
        finally
        {
            if (!ReferenceEquals(_api, api))
            {
                api.Dispose();
            }
        }

        var usage = await api.GetUsageAsync(ct);
        SetUsage(usage.Used, usage.Limit);
    }

    private void Logout(string message)
    {
        _cts?.Cancel();
        _api?.Dispose();
        _api = null;
        SetGame(null);
        _draft.Clear();
        UpdateAttachmentState();
        _loginState.Text = "로그인하지 않았습니다.";
        _profileState.Text = "";
        SetUsage(null, DefaultDailyLimit);
        SetStatus(message);
        UpdateUiState();
    }

    private async Task SaveSettingsAsync(CancellationToken ct)
    {
        var api = RequireApi();
        var region = _region.Text.Trim();
        if (region.Length == 0)
        {
            region = "KR";
            _region.Text = region;
        }
        var request = new UserSettingsRequest
        {
            RiotGameName = NullIfEmpty(_riotName.Text),
            RiotTagLine = NullIfEmpty(_riotTag.Text.Trim().TrimStart('#')),
            Region = region,
            Model = (_model.SelectedItem as ModelOption ?? ModelOption.All[0]).Id,
        };
        SetStatus("설정을 저장하는 중입니다.");
        var user = await api.SaveSettingsAsync(request, ct);
        ApplyUser(user);
        SetStatus("설정을 저장했습니다.");
    }

    private static string? NullIfEmpty(string text)
    {
        var trimmed = text.Trim();
        return trimmed.Length == 0 ? null : trimmed;
    }

    private async Task RefreshProfileAsync(CancellationToken ct)
    {
        var api = RequireApi();
        SetStatus("전적을 갱신하는 중입니다. 시간이 걸릴 수 있습니다.");
        var result = await api.RefreshProfileAsync(ct);
        var time = FormatTime(result.UpdatedAt);
        _profileState.Text = time.Length == 0 ? "" : $"전적 갱신 시각 {time}";
        BeginLogEntry($"전적 갱신 {DateTime.Now:HH:mm}");
        AppendLog((string.IsNullOrWhiteSpace(result.Summary) ? "요약이 없습니다." : result.Summary.Trim()) + "\n");
        SetStatus("전적을 갱신했습니다.");
    }

    private async Task NewGameAsync(CancellationToken ct)
    {
        var api = RequireApi();
        SetStatus("새 게임을 만드는 중입니다.");
        SetGame(await api.CreateGameAsync(ct));
        // 새 게임은 server에서도 새 맥락으로 시작한다. 지난 게임의 기록과 첨부를 비운다.
        ClearLog();
        _draft.Clear();
        UpdateAttachmentState();
        SetStatus("새 게임을 시작했습니다.");
    }

    /// <summary>게임 번호가 아직 없으면 만든다.</summary>
    private async Task<long> EnsureGameAsync(CoachApiClient api, CancellationToken ct)
    {
        if (_gameId is null)
        {
            SetGame(await api.CreateGameAsync(ct));
        }
        return _gameId!.Value;
    }

    /// <summary>모니터 combo에서 고른 모니터의 영역. 고른 모니터가 없어졌으면 false를 돌려준다.</summary>
    private bool TryGetCaptureBounds(out Rectangle bounds)
    {
        var screens = Screen.AllScreens;
        var index = _monitor.SelectedIndex;
        if (index < 0 || index >= screens.Length)
        {
            bounds = Rectangle.Empty;
            ReloadMonitors(-1);
            SetStatus("모니터를 다시 선택해 주세요.");
            return false;
        }
        bounds = screens[index].Bounds;
        return true;
    }

    /// <summary>
    /// 고른 모니터를 찍는 함수. 캡처 관문을 지난 뒤에만 불린다.
    /// 우리 창이 그 모니터와 겹치면(모니터 한 대) 찍는 동안만 창을 숨겼다가 되돌린다.
    /// </summary>
    private Func<CancellationToken, Task<byte[]>> CaptureOf(Rectangle bounds) => async ct =>
    {
        var monitor = new ScreenRect(bounds.X, bounds.Y, bounds.Width, bounds.Height);
        using var bitmap = await OwnWindowCapture.CaptureAsync(_ownWindow, monitor, () => ScreenCapture.Capture(bounds), ct);
        // 줄이고 JPEG로 만드는 일은 창을 되돌린 뒤에 한다.
        return ImageEncoder.ToUploadJpeg(bitmap);
    };

    private static bool IsCaptureFailure(Exception e) => e is Win32Exception or ExternalException or ArgumentException;

    private async Task ChampSelectAsync(CancellationToken ct)
    {
        var api = RequireApi();
        // 붙여 넣은 이미지가 있으면 그것을 쓴다. 툴이 찍지 않으므로 모니터도 게임 실행 여부도 볼 필요가 없다.
        var bounds = Rectangle.Empty;
        if (!_draft.HasPastedImage)
        {
            if (!TryGetCaptureBounds(out bounds))
            {
                return;
            }
            SetStatus("게임 실행 여부를 확인하는 중입니다.");
        }
        var note = ChatRules.NormalizeText(_input.Text);

        var gameId = await EnsureGameAsync(api, ct);

        // 직접 찍을 때는 캡처 관문을 지난다. Live Client Data가 응답하면 게임 중이므로 캡처하지 않는다.
        ChampSelectImage image;
        try
        {
            image = await Task.Run(
                () => _draft.ImageForChampSelectAsync(_live.FetchAsync, CaptureOf(bounds), ct), ct);
        }
        catch (Exception e) when (IsCaptureFailure(e))
        {
            SetStatus("화면을 캡처하지 못했습니다.");
            return;
        }
        if (image.Jpeg is null)
        {
            SetStatus("게임 중에는 화면을 캡처하지 않습니다. 게임 중 추천을 사용해 주세요.");
            return;
        }

        var body = image.Pasted is null ? "[챔피언 선택 분석]" : "[챔피언 선택 분석]\n(첨부: 붙여 넣은 이미지)";
        LogUser(note.Length == 0 ? body : $"{body}\n{note}");
        _input.Clear();
        SetStatus("화면을 보내는 중입니다.");
        var events = api.ChampSelectAsync(gameId, image.Jpeg, CoachApiClient.JpegContentType, note, ct);
        if (await StreamAnswerAsync(events, note, ct))
        {
            // 쓴 이미지만 비운다. 직접 찍은 경우에는 비울 것이 없다.
            _draft.MarkSent(image.Pasted, null);
            UpdateAttachmentState();
        }
    }

    private async Task InGameAsync(CancellationToken ct)
    {
        var api = RequireApi();
        var note = ChatRules.NormalizeText(_input.Text);

        SetStatus("게임 정보를 읽는 중입니다.");
        var live = await _live.FetchAsync(ct);
        if (live.Status == LiveDataStatus.NotRunning)
        {
            SetStatus("진행 중인 게임이 없습니다.");
            return;
        }
        if (live.Status != LiveDataStatus.Ok || live.Data is null)
        {
            SetStatus("게임 정보를 아직 읽을 수 없습니다. 잠시 후 다시 눌러 주세요.");
            return;
        }
        // 플레이어 이름은 PC 밖으로 내보내지 않는다.
        var sanitized = LiveDataSanitizer.Sanitize(live.Data);

        var gameId = await EnsureGameAsync(api, ct);
        LogUser(note.Length == 0 ? "[게임 중 추천]" : $"[게임 중 추천]\n{note}");
        _input.Clear();
        SetStatus("게임 정보를 보내는 중입니다.");
        var events = api.InGameAsync(gameId, sanitized, note, ct);
        await StreamAnswerAsync(events, note, ct);
    }

    // ---- 대화 ----

    /// <summary>
    /// "화면 첨부"를 눌렀을 때만 캡처한다. 챔피언 선택 분석과 같은 관문을 지나므로 게임 중에는 캡처하지 않는다.
    /// 보낼 때는 캡처하지 않고 여기서 첨부해 둔 것만 보낸다.
    /// </summary>
    private async Task AttachScreenAsync(CancellationToken ct)
    {
        RequireApi();
        if (!TryGetCaptureBounds(out var bounds))
        {
            return;
        }
        SetStatus("게임 실행 여부를 확인하는 중입니다.");
        ScreenAttachResult result;
        try
        {
            result = await Task.Run(
                () => _draft.AttachScreenAsync(_live.FetchAsync, CaptureOf(bounds), ct), ct);
        }
        catch (Exception e) when (IsCaptureFailure(e))
        {
            SetStatus("화면을 캡처하지 못했습니다.");
            return;
        }
        if (result == ScreenAttachResult.GameRunning)
        {
            SetStatus("게임 중에는 캡처하지 않으니 직접 찍은 화면을 Ctrl+V로 붙여 넣어 주세요.");
            return;
        }
        _imageAttachedAt = DateTime.Now;
        UpdateAttachmentState();
        SetStatus("화면을 첨부했습니다. 다음 메시지와 함께 보냅니다.");
    }

    private static bool IsPasteKey(KeyEventArgs e) =>
        (e.KeyCode == Keys.V && e.Control && !e.Shift && !e.Alt) ||
        (e.KeyCode == Keys.Insert && e.Shift && !e.Control && !e.Alt);

    /// <summary>
    /// 입력 상자에서 붙여넣기를 눌렀을 때 부른다. clipboard에 글자 없이 이미지만 있으면 첨부하고 true를 돌려준다.
    /// 사용자가 직접 찍은 이미지이므로 게임 실행 여부를 확인하지 않고, 요청을 보내는 중에도 받는다.
    /// </summary>
    private bool TryAttachFromClipboard()
    {
        try
        {
            var files = Clipboard.ContainsFileDropList()
                ? Clipboard.GetFileDropList().Cast<string?>().Select(f => f ?? "").ToArray()
                : null;
            switch (PasteRules.Decide(Clipboard.ContainsText(), Clipboard.ContainsImage(), files))
            {
                case PasteAction.AttachImage:
                    using (var image = Clipboard.GetImage())
                    {
                        if (image is null)
                        {
                            SetStatus("이미지를 읽지 못했습니다.");
                        }
                        else
                        {
                            AttachPasted(() => ImageEncoder.ToUploadJpeg(image));
                        }
                    }
                    return true;
                case PasteAction.AttachImageFile:
                    AttachPastedFile(PasteRules.SingleImageFile(files)!);
                    return true;
                default:
                    return false;
            }
        }
        catch (ExternalException)
        {
            // 다른 프로그램이 clipboard를 잡고 있다. 기본 붙여넣기에 맡긴다.
            return false;
        }
    }

    /// <summary>끌어다 놓은 것이 이미지 파일 하나일 때만 그 경로를 돌려준다.</summary>
    private static string? DroppedImageFile(IDataObject? data) =>
        data is not null && data.GetDataPresent(DataFormats.FileDrop) && data.GetData(DataFormats.FileDrop) is string[] files
            ? PasteRules.SingleImageFile(files)
            : null;

    private void AttachPastedFile(string path) => AttachPasted(() => ImageEncoder.FileToUploadJpeg(path));

    private void AttachPasted(Func<byte[]> encode)
    {
        if (_api is null)
        {
            SetStatus("로그인한 뒤에 이미지를 붙여 넣어 주세요.");
            return;
        }
        byte[] jpeg;
        try
        {
            jpeg = encode();
        }
        catch (Exception e) when (IsCaptureFailure(e) || e is IOException or UnauthorizedAccessException)
        {
            SetStatus("이미지를 읽지 못했습니다.");
            return;
        }
        _draft.AttachPastedImage(jpeg);
        _imageAttachedAt = DateTime.Now;
        UpdateAttachmentState();
        SetStatus("붙여 넣은 이미지를 첨부했습니다. 다음 메시지와 함께 보냅니다.");
    }

    private async Task AttachLiveDataAsync(CancellationToken ct)
    {
        RequireApi();
        SetStatus("게임 정보를 읽는 중입니다.");
        // 이름을 지우는 일은 ChatDraft가 맡는다.
        var status = await _draft.AttachLiveDataAsync(_live.FetchAsync, ct);
        switch (status)
        {
            case LiveDataStatus.NotRunning:
                SetStatus("진행 중인 게임이 없습니다. 첨부하지 않았습니다.");
                break;
            case LiveDataStatus.NotReady:
                SetStatus("게임 정보를 아직 읽을 수 없습니다. 잠시 후 다시 눌러 주세요.");
                break;
            default:
                _liveAttached.Text = $"게임 상황 첨부됨 {DateTime.Now:HH:mm}";
                UpdateAttachmentState();
                SetStatus("게임 상황을 첨부했습니다. 다음 메시지와 함께 보냅니다.");
                break;
        }
    }

    private async Task SendChatAsync(CancellationToken ct)
    {
        var api = RequireApi();
        if (!ChatRules.TryNormalizeQuestion(_input.Text, out var question, out var error))
        {
            SetStatus(error);
            return;
        }
        var gameId = await EnsureGameAsync(api, ct);

        var image = _draft.Image;
        var liveData = _draft.LiveData;
        var attached = new List<string>();
        if (image is not null)
        {
            attached.Add(image.Source == DraftImageSource.Pasted ? "붙여 넣은 이미지" : "화면");
        }
        if (liveData is not null)
        {
            attached.Add("게임 상황");
        }
        LogUser(attached.Count == 0 ? question : $"{question}\n(첨부: {string.Join(", ", attached)})");
        _input.Clear();

        SetStatus("메시지를 보내는 중입니다.");
        var events = api.ChatAsync(
            gameId, question, image?.Jpeg, image is null ? null : CoachApiClient.JpegContentType, liveData, ct);
        if (await StreamAnswerAsync(events, question, ct))
        {
            // 첨부는 메시지 하나에만 쓴다. 답변을 받는 동안 새로 붙여 넣은 이미지는 남긴다.
            _draft.MarkSent(image, liveData);
            UpdateAttachmentState();
        }
    }

    /// <summary>
    /// 답변 stream을 받아 대화 기록에 이어 붙인다. done까지 받으면 true를 돌려준다.
    /// 끝까지 받지 못하면 다시 보낼 수 있게 sentText를 입력 상자에 되돌린다.
    /// </summary>
    private async Task<bool> StreamAnswerAsync(IAsyncEnumerable<AdviceEvent> events, string sentText, CancellationToken ct)
    {
        BeginLogEntry("Claude");
        var completed = false;
        try
        {
            await foreach (var advice in events.WithCancellation(ct))
            {
                switch (advice)
                {
                    case AdviceEvent.Status status:
                        SetStatus(status.Message);
                        break;
                    case AdviceEvent.Delta delta:
                        AppendLog(delta.Text);
                        break;
                    case AdviceEvent.Done done:
                        SetUsage(done.Used, done.Limit);
                        SetStatus("답변을 모두 받았습니다.");
                        completed = true;
                        break;
                    case AdviceEvent.Error error:
                        AppendLogLine($"오류: {error.Message}");
                        SetStatus(error.Message);
                        break;
                }
            }
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed)
            {
                AppendLogLine("(중지했습니다.)");
            }
            throw;
        }
        catch (ApiException e)
        {
            if (!IsDisposed)
            {
                AppendLogLine($"오류: {e.Message}");
            }
            throw;
        }
        finally
        {
            if (!completed && !IsDisposed && _input.TextLength == 0)
            {
                _input.Text = TextNormalizer.ToWindowsNewlines(sentText);
            }
        }
        return completed;
    }
}
