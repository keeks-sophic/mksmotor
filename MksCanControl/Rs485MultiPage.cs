using System.IO.Ports;
using System.Windows.Forms;

namespace MksCanControl;

public sealed class Rs485MultiPage : UserControl
{
    private readonly string _configPath;
    private readonly ComboBox _portCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox _serialBaudCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly NumericUpDown _timeoutNumeric = new() { Minimum = 100, Maximum = 10000, Increment = 100, Width = 90 };
    private readonly Button _refreshPortsButton = new() { Text = "Refresh Ports", AutoSize = true };
    private readonly Button _saveConfigButton = new() { Text = "Save Config", AutoSize = true };
    private readonly Button _connectButton = new() { Text = "Connect", AutoSize = true };
    private readonly Button _disconnectButton = new() { Text = "Disconnect", AutoSize = true, Enabled = false };
    private readonly Label _connectionLabel = new() { Text = "Disconnected", AutoSize = true };
    private readonly Button _readAllButton = new() { Text = "Read All", AutoSize = true };
    private readonly Button _startAllButton = new() { Text = "Start All", AutoSize = true };
    private readonly Button _stopAllButton = new() { Text = "Stop All", AutoSize = true };
    private readonly Button _estopAllButton = new() { Text = "E-Stop All", AutoSize = true };
    private readonly Button _calibrateAllButton = new() { Text = "Calibrate All", AutoSize = true };
    private readonly TextBox _logBox = new()
    {
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Vertical,
        Dock = DockStyle.Fill
    };
    private readonly TextBox _traceBox = new()
    {
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Vertical,
        Dock = DockStyle.Fill,
        Font = new Font("Consolas", 9F)
    };

    private readonly List<MotorCard> _motorCards;
    private Rs485SerialTransport? _transport;
    private bool _busy;

    public Rs485MultiPage(string configPath)
    {
        _configPath = configPath;
        Dock = DockStyle.Fill;

        _serialBaudCombo.Items.AddRange(["9600", "19200", "38400", "57600", "115200", "256000"]);
        _motorCards =
        [
            CreateMotorCard(1),
            CreateMotorCard(2),
            CreateMotorCard(3),
            CreateMotorCard(4)
        ];

        Controls.Add(BuildRootLayout());
        WireEvents();
        LoadConfigIntoForm();
        RefreshPortList();
        SetActionState();
    }

    protected override async void OnHandleDestroyed(EventArgs e)
    {
        base.OnHandleDestroyed(e);
        if (_transport is not null)
        {
            _transport.TraceReceived -= TransportOnTraceReceived;
            await _transport.DisposeAsync();
            _transport = null;
        }
    }

    private Control BuildRootLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(8)
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 45));

        root.Controls.Add(BuildConnectionPanel(), 0, 0);
        root.Controls.Add(BuildGlobalActionsPanel(), 0, 1);
        root.Controls.Add(BuildMotorDashboard(), 0, 2);
        root.Controls.Add(BuildTraceAndLogPanel(), 0, 3);
        return root;
    }

    private Control BuildConnectionPanel()
    {
        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            WrapContents = true
        };

        panel.Controls.Add(new Label { Text = "Port", AutoSize = true, Margin = new Padding(3, 8, 3, 3) });
        panel.Controls.Add(_portCombo);
        panel.Controls.Add(_refreshPortsButton);
        panel.Controls.Add(new Label { Text = "RS485 baud", AutoSize = true, Margin = new Padding(12, 8, 3, 3) });
        panel.Controls.Add(_serialBaudCombo);
        panel.Controls.Add(new Label { Text = "Timeout ms", AutoSize = true, Margin = new Padding(12, 8, 3, 3) });
        panel.Controls.Add(_timeoutNumeric);
        panel.Controls.Add(_saveConfigButton);
        panel.Controls.Add(_connectButton);
        panel.Controls.Add(_disconnectButton);
        panel.Controls.Add(new Label { Text = "State:", AutoSize = true, Margin = new Padding(12, 8, 3, 3) });
        panel.Controls.Add(_connectionLabel);
        return WrapGroup("RS485 4-Motor Connection", panel);
    }

    private Control BuildGlobalActionsPanel()
    {
        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            WrapContents = true
        };
        panel.Controls.Add(new Label
        {
            Text = "Addresses fixed to 1, 2, 3, 4",
            AutoSize = true,
            Margin = new Padding(3, 8, 12, 3)
        });
        panel.Controls.Add(_readAllButton);
        panel.Controls.Add(_startAllButton);
        panel.Controls.Add(_stopAllButton);
        panel.Controls.Add(_estopAllButton);
        panel.Controls.Add(_calibrateAllButton);
        panel.Controls.Add(new Label
        {
            Text = "Calibrate only with motors unloaded.",
            AutoSize = true,
            Margin = new Padding(12, 8, 3, 3)
        });
        return WrapGroup("Global Actions", panel);
    }

    private Control BuildMotorDashboard()
    {
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 50));

        for (var i = 0; i < _motorCards.Count; i++)
        {
            grid.Controls.Add(_motorCards[i].Group, i % 2, i / 2);
        }

        return WrapGroup("Independent Motor Control", grid);
    }

    private Control BuildTraceAndLogPanel()
    {
        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            SplitterDistance = 520
        };
        split.Panel1.Controls.Add(WrapGroup("RS485 4-Motor Log", _logBox));
        split.Panel2.Controls.Add(WrapGroup("Raw RS485 Trace", _traceBox));
        return split;
    }

    private MotorCard CreateMotorCard(int address)
    {
        var directionCombo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 72 };
        directionCombo.Items.AddRange(["CCW", "CW"]);
        directionCombo.SelectedItem = "CCW";

        var speedText = new TextBox { Text = "320", Width = 72 };
        var accText = new TextBox { Text = "2", Width = 56 };
        var stateLabel = new Label { Text = "State: Idle", AutoSize = true };
        var detailLabel = new Label
        {
            Text = "No status read yet.",
            AutoSize = true,
            MaximumSize = new Size(420, 0)
        };
        var readButton = new Button { Text = "Read", AutoSize = true };
        var runButton = new Button { Text = "Run", AutoSize = true };
        var stopButton = new Button { Text = "Stop", AutoSize = true };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(6)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var settingsRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            WrapContents = true
        };
        settingsRow.Controls.Add(new Label { Text = "Dir", AutoSize = true, Margin = new Padding(0, 8, 3, 3) });
        settingsRow.Controls.Add(directionCombo);
        settingsRow.Controls.Add(new Label { Text = "Speed", AutoSize = true, Margin = new Padding(10, 8, 3, 3) });
        settingsRow.Controls.Add(speedText);
        settingsRow.Controls.Add(new Label { Text = "Acc", AutoSize = true, Margin = new Padding(10, 8, 3, 3) });
        settingsRow.Controls.Add(accText);

        var buttonRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            WrapContents = true
        };
        buttonRow.Controls.Add(readButton);
        buttonRow.Controls.Add(runButton);
        buttonRow.Controls.Add(stopButton);

        var statusPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false
        };
        statusPanel.Controls.Add(stateLabel);
        statusPanel.Controls.Add(detailLabel);

        layout.Controls.Add(settingsRow, 0, 0);
        layout.Controls.Add(buttonRow, 0, 1);
        layout.Controls.Add(statusPanel, 0, 2);

        var group = new GroupBox
        {
            Text = $"Motor {address} (Addr 0x{address:X2})",
            Dock = DockStyle.Fill
        };
        group.Controls.Add(layout);

        return new MotorCard(address, group, directionCombo, speedText, accText, stateLabel, detailLabel, readButton, runButton, stopButton);
    }

    private void WireEvents()
    {
        _refreshPortsButton.Click += (_, _) => RefreshPortList();
        _saveConfigButton.Click += async (_, _) => await SaveConfigAsync();
        _connectButton.Click += async (_, _) => await ConnectAsync();
        _disconnectButton.Click += async (_, _) => await DisconnectAsync();

        _readAllButton.Click += async (_, _) => await RunActionAsync("Read all", ReadAllStatusesAsync);
        _startAllButton.Click += async (_, _) => await RunActionAsync("Start all", StartAllAsync);
        _stopAllButton.Click += async (_, _) => await RunActionAsync("Stop all", StopAllAsync);
        _estopAllButton.Click += async (_, _) => await RunActionAsync("E-Stop all", EmergencyStopAllAsync);
        _calibrateAllButton.Click += async (_, _) => await RunActionAsync("Calibrate all", CalibrateAllAsync);

        foreach (var card in _motorCards)
        {
            var currentCard = card;
            currentCard.ReadButton.Click += async (_, _) => await RunMotorActionAsync(currentCard, "Read", ReadMotorStatusAsync);
            currentCard.RunButton.Click += async (_, _) => await RunMotorActionAsync(currentCard, "Run", RunMotorAsync);
            currentCard.StopButton.Click += async (_, _) => await RunMotorActionAsync(currentCard, "Stop", StopMotorAsync);
        }
    }

    private void LoadConfigIntoForm()
    {
        AppConfig config;
        try
        {
            config = AppConfig.Load(_configPath);
        }
        catch
        {
            config = new AppConfig();
        }

        _serialBaudCombo.SelectedItem = config.Rs485.SerialBaudRate.ToString();
        _timeoutNumeric.Value = config.Rs485.CommandTimeoutMs;
    }

    private void RefreshPortList()
    {
        var current = _portCombo.Text;
        var ports = SerialPort.GetPortNames().OrderBy(static p => p, StringComparer.OrdinalIgnoreCase).ToArray();
        _portCombo.Items.Clear();
        _portCombo.Items.AddRange(ports);

        if (!string.IsNullOrWhiteSpace(current) && ports.Contains(current, StringComparer.OrdinalIgnoreCase))
        {
            _portCombo.SelectedItem = current;
        }
        else if (ports.Length > 0)
        {
            _portCombo.SelectedIndex = 0;
        }
        else
        {
            _portCombo.Text = current;
        }

        try
        {
            var config = AppConfig.Load(_configPath);
            if (ports.Contains(config.Rs485.PortName, StringComparer.OrdinalIgnoreCase))
            {
                _portCombo.SelectedItem = config.Rs485.PortName;
            }
            else if (string.IsNullOrWhiteSpace(_portCombo.Text))
            {
                _portCombo.Text = config.Rs485.PortName;
            }
        }
        catch
        {
        }
    }

    private AppConfig BuildMergedConfig()
    {
        AppConfig existing;
        try
        {
            existing = AppConfig.Load(_configPath);
        }
        catch
        {
            existing = new AppConfig();
        }

        return new AppConfig
        {
            Slcan = existing.Slcan,
            Device = existing.Device,
            Rs485 = new Rs485Config
            {
                PortName = _portCombo.Text,
                SerialBaudRate = ParseInteger(_serialBaudCombo.Text),
                CommandTimeoutMs = (int)_timeoutNumeric.Value
            },
            Rs485Device = existing.Rs485Device
        };
    }

    private async Task SaveConfigAsync()
    {
        try
        {
            var config = BuildMergedConfig();
            config.Save(_configPath);
            AppendLog($"Saved config to {_configPath}");
        }
        catch (Exception ex)
        {
            AppendLog($"Save config failed: {ex.Message}");
            await Task.CompletedTask;
        }
    }

    private async Task ConnectAsync()
    {
        if (_busy || _transport is not null)
        {
            return;
        }

        try
        {
            _busy = true;
            SetActionState();

            var config = BuildMergedConfig();
            config.Save(_configPath);

            _transport = new Rs485SerialTransport(config.Rs485);
            _transport.TraceReceived += TransportOnTraceReceived;
            await _transport.OpenAsync(CancellationToken.None);
            _connectionLabel.Text = $"Connected to {config.Rs485.PortName} @ {config.Rs485.SerialBaudRate}";
            AppendLog($"Connected: port={config.Rs485.PortName}, baud={config.Rs485.SerialBaudRate}");
        }
        catch (Exception ex)
        {
            _connectionLabel.Text = "Disconnected";
            AppendLog($"Connect failed: {ex.Message}");
            if (_transport is not null)
            {
                _transport.TraceReceived -= TransportOnTraceReceived;
                await _transport.DisposeAsync();
                _transport = null;
            }
        }
        finally
        {
            _busy = false;
            SetActionState();
        }
    }

    private async Task DisconnectAsync()
    {
        if (_busy)
        {
            return;
        }

        _busy = true;
        SetActionState();

        try
        {
            if (_transport is not null)
            {
                _transport.TraceReceived -= TransportOnTraceReceived;
                await _transport.DisposeAsync();
            }

            _transport = null;
            _connectionLabel.Text = "Disconnected";
            AppendLog("Disconnected");
        }
        finally
        {
            _busy = false;
            SetActionState();
        }
    }

    private async Task RunActionAsync(string name, Func<CancellationToken, Task> action)
    {
        if (_busy)
        {
            return;
        }

        if (_transport is null)
        {
            AppendLog("Not connected");
            return;
        }

        try
        {
            _busy = true;
            SetActionState();
            AppendLog($"{name}...");
            await action(CancellationToken.None);
            AppendLog($"{name} done");
        }
        catch (Exception ex)
        {
            AppendLog($"{name} failed: {ex.Message}");
        }
        finally
        {
            _busy = false;
            SetActionState();
        }
    }

    private async Task RunMotorActionAsync(MotorCard card, string name, Func<MotorCard, Rs485ServoClient, CancellationToken, Task> action)
    {
        if (_busy)
        {
            return;
        }

        if (_transport is null)
        {
            AppendLog("Not connected");
            return;
        }

        try
        {
            _busy = true;
            SetActionState();
            AppendLog($"{name} motor {card.Address}...");
            await action(card, CreateClient(card.Address), CancellationToken.None);
            AppendLog($"{name} motor {card.Address} done");
        }
        catch (Exception ex)
        {
            SetMotorError(card, ex.Message);
            AppendLog($"{name} motor {card.Address} failed: {ex.Message}");
        }
        finally
        {
            _busy = false;
            SetActionState();
        }
    }

    private async Task ReadAllStatusesAsync(CancellationToken cancellationToken)
    {
        foreach (var card in _motorCards)
        {
            try
            {
                await ReadMotorStatusAsync(card, CreateClient(card.Address), cancellationToken);
            }
            catch (Exception ex)
            {
                SetMotorError(card, ex.Message);
                AppendLog($"Read motor {card.Address} failed: {ex.Message}");
            }
        }
    }

    private async Task StartAllAsync(CancellationToken cancellationToken)
    {
        foreach (var card in _motorCards)
        {
            try
            {
                await RunMotorAsync(card, CreateClient(card.Address), cancellationToken);
            }
            catch (Exception ex)
            {
                SetMotorError(card, ex.Message);
                AppendLog($"Start motor {card.Address} failed: {ex.Message}");
            }
        }
    }

    private async Task StopAllAsync(CancellationToken cancellationToken)
    {
        foreach (var card in _motorCards)
        {
            try
            {
                await StopMotorAsync(card, CreateClient(card.Address), cancellationToken);
            }
            catch (Exception ex)
            {
                SetMotorError(card, ex.Message);
                AppendLog($"Stop motor {card.Address} failed: {ex.Message}");
            }
        }
    }

    private async Task EmergencyStopAllAsync(CancellationToken cancellationToken)
    {
        foreach (var card in _motorCards)
        {
            try
            {
                var reply = await CreateClient(card.Address).EmergencyStopAsync(cancellationToken);
                SetMotorActionResult(card, "E-Stop", reply);
            }
            catch (Exception ex)
            {
                SetMotorError(card, ex.Message);
                AppendLog($"E-Stop motor {card.Address} failed: {ex.Message}");
            }
        }
    }

    private async Task CalibrateAllAsync(CancellationToken cancellationToken)
    {
        AppendLog("Calibrate all requires motors to be unloaded.");
        foreach (var card in _motorCards)
        {
            try
            {
                var reply = await CreateClient(card.Address).CalibrateAsync(cancellationToken);
                SetMotorActionResult(card, "Calibrate", reply);
            }
            catch (Exception ex)
            {
                SetMotorError(card, ex.Message);
                AppendLog($"Calibrate motor {card.Address} failed: {ex.Message}");
            }
        }
    }

    private async Task ReadMotorStatusAsync(MotorCard card, Rs485ServoClient client, CancellationToken cancellationToken)
    {
        var packet = await client.ReadAllStatusAsync(cancellationToken);
        var speed = Rs485ServoProtocol.ReadInt16BigEndian(packet.AsSpan(10, 2));
        var en = packet[27] == 0 ? "Disabled" : "Enabled";
        var zero = packet[28] switch
        {
            0 => "Going to zero",
            1 => "Zero success",
            2 => "Zero failed",
            _ => $"Unknown ({packet[28]})"
        };
        var protect = packet[29] == 0 ? "No" : "Yes";

        card.StateLabel.Text = "State: Online";
        card.DetailLabel.Text = $"Speed {speed} RPM | En {en} | Zero {zero} | Protect {protect}";
    }

    private async Task RunMotorAsync(MotorCard card, Rs485ServoClient client, CancellationToken cancellationToken)
    {
        var clockwise = string.Equals(card.DirectionCombo.SelectedItem?.ToString(), "CW", StringComparison.OrdinalIgnoreCase);
        var speed = ParseInteger(card.SpeedText.Text);
        var acc = checked((byte)ParseInteger(card.AccText.Text));
        var reply = await client.RunSpeedAsync(clockwise, speed, acc, cancellationToken);
        SetMotorActionResult(card, "Run", reply);
    }

    private async Task StopMotorAsync(MotorCard card, Rs485ServoClient client, CancellationToken cancellationToken)
    {
        var acc = checked((byte)ParseInteger(card.AccText.Text));
        var reply = await client.StopSpeedAsync(acc, cancellationToken);
        SetMotorActionResult(card, "Stop", reply);
    }

    private void SetMotorActionResult(MotorCard card, string action, Rs485CommandReply? reply)
    {
        var status = reply?.Status?.ToString() ?? "(none)";
        card.StateLabel.Text = $"State: {action}";
        card.DetailLabel.Text = $"{action} reply status: {status}";
        AppendLog($"{action} motor {card.Address}: status={status}");
    }

    private void SetMotorError(MotorCard card, string message)
    {
        card.StateLabel.Text = "State: Error";
        card.DetailLabel.Text = message;
    }

    private Rs485ServoClient CreateClient(int address)
    {
        return new Rs485ServoClient(
            _transport!,
            new Rs485DeviceConfig
            {
                SlaveAddress = address,
                ExpectResponse = true
            },
            TimeSpan.FromMilliseconds((int)_timeoutNumeric.Value));
    }

    private void TransportOnTraceReceived(object? sender, CanTraceEntry entry)
    {
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            BeginInvoke(() => TransportOnTraceReceived(sender, entry));
            return;
        }

        _traceBox.AppendText($"[{entry.TimestampUtc.ToLocalTime():HH:mm:ss.fff}] {entry.Kind,-9} {entry.Message}{Environment.NewLine}");
    }

    private void SetActionState()
    {
        var connected = _transport is not null;
        _connectButton.Enabled = !_busy && !connected;
        _disconnectButton.Enabled = !_busy && connected;
        _refreshPortsButton.Enabled = !_busy;
        _saveConfigButton.Enabled = !_busy;

        foreach (var control in new Control[]
                 {
                     _readAllButton, _startAllButton, _stopAllButton, _estopAllButton, _calibrateAllButton
                 })
        {
            control.Enabled = !_busy && connected;
        }

        foreach (var card in _motorCards)
        {
            card.ReadButton.Enabled = !_busy && connected;
            card.RunButton.Enabled = !_busy && connected;
            card.StopButton.Enabled = !_busy && connected;
        }
    }

    private static Control WrapGroup(string title, Control content)
    {
        var group = new GroupBox
        {
            Text = title,
            Dock = DockStyle.Fill
        };
        group.Controls.Add(content);
        return group;
    }

    private void AppendLog(string message)
    {
        _logBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
    }

    private static int ParseInteger(string text)
    {
        text = text.Trim();
        if (text.StartsWith("-0x", StringComparison.OrdinalIgnoreCase))
        {
            return -Convert.ToInt32(text[3..], 16);
        }

        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return Convert.ToInt32(text[2..], 16);
        }

        return int.Parse(text);
    }

    private sealed class MotorCard(
        int address,
        GroupBox group,
        ComboBox directionCombo,
        TextBox speedText,
        TextBox accText,
        Label stateLabel,
        Label detailLabel,
        Button readButton,
        Button runButton,
        Button stopButton)
    {
        public int Address { get; } = address;
        public GroupBox Group { get; } = group;
        public ComboBox DirectionCombo { get; } = directionCombo;
        public TextBox SpeedText { get; } = speedText;
        public TextBox AccText { get; } = accText;
        public Label StateLabel { get; } = stateLabel;
        public Label DetailLabel { get; } = detailLabel;
        public Button ReadButton { get; } = readButton;
        public Button RunButton { get; } = runButton;
        public Button StopButton { get; } = stopButton;
    }
}
