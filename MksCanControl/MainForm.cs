using System.IO.Ports;
using System.Windows.Forms;

namespace MksCanControl;

public sealed class MainForm : Form
{
    private readonly string _configPath;
    private readonly ComboBox _portCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox _serialBaudCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox _bitRateCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly NumericUpDown _canIdNumeric = new() { Minimum = 0, Maximum = 0x7FF, Hexadecimal = true, Width = 90 };
    private readonly NumericUpDown _timeoutNumeric = new() { Minimum = 100, Maximum = 10000, Increment = 100, Width = 90 };
    private readonly Button _refreshPortsButton = new() { Text = "Refresh Ports", AutoSize = true };
    private readonly Button _saveConfigButton = new() { Text = "Save Config", AutoSize = true };
    private readonly Button _connectButton = new() { Text = "Connect", AutoSize = true };
    private readonly Button _disconnectButton = new() { Text = "Disconnect", AutoSize = true, Enabled = false };
    private readonly Label _connectionLabel = new() { Text = "Disconnected", AutoSize = true };

    private readonly Button _readStatusButton = new() { Text = "Read Status", AutoSize = true };
    private readonly Button _readParamsButton = new() { Text = "Read Params", AutoSize = true };
    private readonly Button _homeButton = new() { Text = "Home", AutoSize = true };
    private readonly Button _zeroButton = new() { Text = "Set Zero", AutoSize = true };
    private readonly Button _releaseProtectionButton = new() { Text = "Release Protect", AutoSize = true };
    private readonly Button _estopButton = new() { Text = "E-Stop", AutoSize = true };

    private readonly ComboBox _modeCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
    private readonly Button _setModeButton = new() { Text = "Set Mode", AutoSize = true };
    private readonly TextBox _currentText = new() { Text = "1600", Width = 80 };
    private readonly Button _setCurrentButton = new() { Text = "Set Current", AutoSize = true };

    private readonly ComboBox _directionCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 80 };
    private readonly TextBox _speedText = new() { Text = "320", Width = 80 };
    private readonly TextBox _accText = new() { Text = "2", Width = 60 };
    private readonly Button _runSpeedButton = new() { Text = "Run Speed", AutoSize = true };
    private readonly Button _stopSpeedButton = new() { Text = "Stop Speed", AutoSize = true };

    private readonly TextBox _axisText = new() { Text = "0x4000", Width = 100 };
    private readonly Button _moveRelAxisButton = new() { Text = "Move Rel Axis", AutoSize = true };
    private readonly Button _moveAbsAxisButton = new() { Text = "Move Abs Axis", AutoSize = true };

    private readonly TextBox _pulsesText = new() { Text = "64000", Width = 100 };
    private readonly Button _moveRelPulsesButton = new() { Text = "Move Rel Pulses", AutoSize = true };
    private readonly Button _moveAbsPulsesButton = new() { Text = "Move Abs Pulses", AutoSize = true };

    private readonly DataGridView _statusGrid = CreateGrid();
    private readonly DataGridView _parameterGrid = CreateGrid();
    private readonly TextBox _logBox = new()
    {
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Vertical,
        Dock = DockStyle.Fill
    };
    private readonly Button _diagPingButton = new() { Text = "Ping Current ID", AutoSize = true };
    private readonly Button _diagScanIdsButton = new() { Text = "Scan IDs 1-10", AutoSize = true };
    private readonly Button _diagSniffButton = new() { Text = "Sniff 3s", AutoSize = true };
    private readonly Button _diagSweepBitratesButton = new() { Text = "Sweep 125/250/500/1000", AutoSize = true };
    private readonly Button _diagClearTraceButton = new() { Text = "Clear Trace", AutoSize = true };
    private readonly TextBox _diagnosticSummaryBox = new()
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

    private ICanTransport? _transport;
    private MksServoClient? _client;
    private bool _busy;

    public MainForm(string configPath)
    {
        _configPath = configPath;

        Text = "MKS Motor Control";
        Width = 1200;
        Height = 820;
        StartPosition = FormStartPosition.CenterScreen;

        _bitRateCombo.Items.AddRange(["125", "250", "500", "1000"]);
        _serialBaudCombo.Items.AddRange(["115200", "230400", "460800", "921600"]);
        _directionCombo.Items.AddRange(["CCW", "CW"]);
        _directionCombo.SelectedItem = "CCW";

        _modeCombo.Items.AddRange(
        [
            new ModeItem("SR_OPEN", WorkMode.SrOpen),
            new ModeItem("SR_CLOSE", WorkMode.SrClose),
            new ModeItem("SR_VFOC", WorkMode.SrVfoc),
            new ModeItem("CR_OPEN", WorkMode.CrOpen),
            new ModeItem("CR_CLOSE", WorkMode.CrClose),
            new ModeItem("CR_VFOC", WorkMode.CrVfoc)
        ]);
        _modeCombo.DisplayMember = nameof(ModeItem.Name);
        _modeCombo.SelectedIndex = 2;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 6,
            Padding = new Padding(8)
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 45));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 30));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 25));

        root.Controls.Add(BuildConnectionPanel(), 0, 0);
        root.Controls.Add(BuildActionPanel(), 0, 1);
        root.Controls.Add(BuildMotionPanel(), 0, 2);
        root.Controls.Add(BuildDataPanel(), 0, 3);
        root.Controls.Add(BuildDiagnosticsPanel(), 0, 4);
        root.Controls.Add(BuildLogPanel(), 0, 5);

        var tabs = new TabControl
        {
            Dock = DockStyle.Fill
        };
        tabs.TabPages.Add(new TabPage("CAN") { Controls = { root } });
        tabs.TabPages.Add(new TabPage("RS485") { Controls = { new Rs485Page(configPath) } });
        tabs.TabPages.Add(new TabPage("RS485 Multi") { Controls = { new Rs485MultiPage(configPath) } });

        Controls.Add(tabs);

        WireEvents();
        LoadConfigIntoForm();
        RefreshPortList();
    }

    protected override async void OnFormClosed(FormClosedEventArgs e)
    {
        base.OnFormClosed(e);
        if (_transport is not null)
        {
            _transport.TraceReceived -= TransportOnTraceReceived;
            await _transport.DisposeAsync();
            _transport = null;
        }
    }

    private static DataGridView CreateGrid()
    {
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect
        };

        grid.Columns.Add("Name", "Name");
        grid.Columns.Add("Value", "Value");
        return grid;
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
        panel.Controls.Add(new Label { Text = "Serial baud", AutoSize = true, Margin = new Padding(12, 8, 3, 3) });
        panel.Controls.Add(_serialBaudCombo);
        panel.Controls.Add(new Label { Text = "CAN kbps", AutoSize = true, Margin = new Padding(12, 8, 3, 3) });
        panel.Controls.Add(_bitRateCombo);
        panel.Controls.Add(new Label { Text = "CAN ID", AutoSize = true, Margin = new Padding(12, 8, 3, 3) });
        panel.Controls.Add(_canIdNumeric);
        panel.Controls.Add(new Label { Text = "Timeout ms", AutoSize = true, Margin = new Padding(12, 8, 3, 3) });
        panel.Controls.Add(_timeoutNumeric);
        panel.Controls.Add(_saveConfigButton);
        panel.Controls.Add(_connectButton);
        panel.Controls.Add(_disconnectButton);
        panel.Controls.Add(new Label { Text = "State:", AutoSize = true, Margin = new Padding(12, 8, 3, 3) });
        panel.Controls.Add(_connectionLabel);

        return panel;
    }

    private Control BuildActionPanel()
    {
        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            WrapContents = true
        };

        panel.Controls.Add(_readStatusButton);
        panel.Controls.Add(_readParamsButton);
        panel.Controls.Add(_homeButton);
        panel.Controls.Add(_zeroButton);
        panel.Controls.Add(_releaseProtectionButton);
        panel.Controls.Add(_estopButton);

        return panel;
    }

    private Control BuildMotionPanel()
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            AutoSize = true
        };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var setupRow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        setupRow.Controls.Add(new Label { Text = "Mode", AutoSize = true, Margin = new Padding(3, 8, 3, 3) });
        setupRow.Controls.Add(_modeCombo);
        setupRow.Controls.Add(_setModeButton);
        setupRow.Controls.Add(new Label { Text = "Current mA", AutoSize = true, Margin = new Padding(12, 8, 3, 3) });
        setupRow.Controls.Add(_currentText);
        setupRow.Controls.Add(_setCurrentButton);

        var speedRow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        speedRow.Controls.Add(new Label { Text = "Dir", AutoSize = true, Margin = new Padding(3, 8, 3, 3) });
        speedRow.Controls.Add(_directionCombo);
        speedRow.Controls.Add(new Label { Text = "Speed", AutoSize = true, Margin = new Padding(12, 8, 3, 3) });
        speedRow.Controls.Add(_speedText);
        speedRow.Controls.Add(new Label { Text = "Acc", AutoSize = true, Margin = new Padding(12, 8, 3, 3) });
        speedRow.Controls.Add(_accText);
        speedRow.Controls.Add(_runSpeedButton);
        speedRow.Controls.Add(_stopSpeedButton);

        var positionRow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        positionRow.Controls.Add(new Label { Text = "Axis", AutoSize = true, Margin = new Padding(3, 8, 3, 3) });
        positionRow.Controls.Add(_axisText);
        positionRow.Controls.Add(_moveRelAxisButton);
        positionRow.Controls.Add(_moveAbsAxisButton);
        positionRow.Controls.Add(new Label { Text = "Pulses", AutoSize = true, Margin = new Padding(12, 8, 3, 3) });
        positionRow.Controls.Add(_pulsesText);
        positionRow.Controls.Add(_moveRelPulsesButton);
        positionRow.Controls.Add(_moveAbsPulsesButton);

        layout.Controls.Add(setupRow, 0, 0);
        layout.Controls.Add(speedRow, 0, 1);
        layout.Controls.Add(positionRow, 0, 2);
        return layout;
    }

    private Control BuildDataPanel()
    {
        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            SplitterDistance = 550
        };

        split.Panel1.Controls.Add(WrapGroup("Live Status", _statusGrid));
        split.Panel2.Controls.Add(WrapGroup("Decoded Parameters", _parameterGrid));
        return split;
    }

    private Control BuildDiagnosticsPanel()
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2
        };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var buttonRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            WrapContents = true
        };
        buttonRow.Controls.Add(_diagPingButton);
        buttonRow.Controls.Add(_diagScanIdsButton);
        buttonRow.Controls.Add(_diagSniffButton);
        buttonRow.Controls.Add(_diagSweepBitratesButton);
        buttonRow.Controls.Add(_diagClearTraceButton);

        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            SplitterDistance = 420
        };
        split.Panel1.Controls.Add(WrapGroup("Diagnostic Summary", _diagnosticSummaryBox));
        split.Panel2.Controls.Add(WrapGroup("Raw CAN Trace", _traceBox));

        layout.Controls.Add(buttonRow, 0, 0);
        layout.Controls.Add(split, 0, 1);
        return WrapGroup("Diagnostics", layout);
    }

    private Control BuildLogPanel() => WrapGroup("Log", _logBox);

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

    private void WireEvents()
    {
        _refreshPortsButton.Click += (_, _) => RefreshPortList();
        _saveConfigButton.Click += async (_, _) => await SaveConfigAsync();
        _connectButton.Click += async (_, _) => await ConnectAsync();
        _disconnectButton.Click += async (_, _) => await DisconnectAsync();

        _readStatusButton.Click += async (_, _) => await RunClientActionAsync("Read status", async (client, token) =>
        {
            var snapshot = await MksParameterReader.ReadStatusAsync(client, token);
            SetGridRows(_statusGrid, snapshot.ToRows());
        });

        _readParamsButton.Click += async (_, _) => await RunClientActionAsync("Read parameters", async (client, token) =>
        {
            var snapshot = await MksParameterReader.ReadFriendlyParametersAsync(client, token);
            SetGridRows(_parameterGrid, snapshot.Values);
        });

        _homeButton.Click += async (_, _) => await RunClientActionAsync("Home", async (client, token) =>
        {
            LogReply(await client.GoHomeAsync(token));
        });

        _zeroButton.Click += async (_, _) => await RunClientActionAsync("Set axis zero", async (client, token) =>
        {
            LogReply(await client.SetAxisZeroAsync(token));
        });

        _releaseProtectionButton.Click += async (_, _) => await RunClientActionAsync("Release protection", async (client, token) =>
        {
            LogReply(await client.ReleaseProtectionAsync(token));
        });

        _estopButton.Click += async (_, _) => await RunClientActionAsync("Emergency stop", async (client, token) =>
        {
            LogReply(await client.EmergencyStopAsync(token));
        });

        _setModeButton.Click += async (_, _) => await RunClientActionAsync("Set mode", async (client, token) =>
        {
            var mode = ((ModeItem)_modeCombo.SelectedItem!).Value;
            LogReply(await client.SetModeAsync(mode, token));
        });

        _setCurrentButton.Click += async (_, _) => await RunClientActionAsync("Set current", async (client, token) =>
        {
            LogReply(await client.SetCurrentAsync((ushort)ParseInteger(_currentText.Text), token));
        });

        _runSpeedButton.Click += async (_, _) => await RunClientActionAsync("Run speed", async (client, token) =>
        {
            LogReply(await client.RunSpeedAsync(IsClockwise(), ParseInteger(_speedText.Text), (byte)ParseInteger(_accText.Text), token));
        });

        _stopSpeedButton.Click += async (_, _) => await RunClientActionAsync("Stop speed", async (client, token) =>
        {
            LogReply(await client.StopSpeedAsync((byte)ParseInteger(_accText.Text), token));
        });

        _moveRelAxisButton.Click += async (_, _) => await RunClientActionAsync("Move relative axis", async (client, token) =>
        {
            LogReply(await client.MoveRelativeAxisAsync(ParseInteger(_speedText.Text), (byte)ParseInteger(_accText.Text), ParseInteger(_axisText.Text), token));
        });

        _moveAbsAxisButton.Click += async (_, _) => await RunClientActionAsync("Move absolute axis", async (client, token) =>
        {
            LogReply(await client.MoveAbsoluteAxisAsync(ParseInteger(_speedText.Text), (byte)ParseInteger(_accText.Text), ParseInteger(_axisText.Text), token));
        });

        _moveRelPulsesButton.Click += async (_, _) => await RunClientActionAsync("Move relative pulses", async (client, token) =>
        {
            LogReply(await client.MoveRelativePulsesAsync(IsClockwise(), ParseInteger(_speedText.Text), (byte)ParseInteger(_accText.Text), ParseInteger(_pulsesText.Text), token));
        });

        _moveAbsPulsesButton.Click += async (_, _) => await RunClientActionAsync("Move absolute pulses", async (client, token) =>
        {
            LogReply(await client.MoveAbsolutePulsesAsync(ParseInteger(_speedText.Text), (byte)ParseInteger(_accText.Text), ParseInteger(_pulsesText.Text), token));
        });

        _diagPingButton.Click += async (_, _) => await RunDiagnosticActionAsync("Ping current ID", PingCurrentIdAsync);
        _diagScanIdsButton.Click += async (_, _) => await RunDiagnosticActionAsync("Scan IDs 1..10", ScanIdsAsync);
        _diagSniffButton.Click += async (_, _) => await RunDiagnosticActionAsync("Passive sniff", SniffBusAsync);
        _diagSweepBitratesButton.Click += async (_, _) => await RunDiagnosticActionAsync("Bitrate sweep", SweepBitratesAsync);
        _diagClearTraceButton.Click += (_, _) =>
        {
            _traceBox.Clear();
            _diagnosticSummaryBox.Clear();
        };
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

        _bitRateCombo.SelectedItem = config.Slcan.CanBitRateKbps.ToString();
        _serialBaudCombo.SelectedItem = config.Slcan.SerialBaudRate.ToString();
        _canIdNumeric.Value = config.Device.CanId;
        _timeoutNumeric.Value = config.Slcan.CommandTimeoutMs;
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
            if (ports.Contains(config.Slcan.PortName, StringComparer.OrdinalIgnoreCase))
            {
                _portCombo.SelectedItem = config.Slcan.PortName;
            }
            else if (string.IsNullOrWhiteSpace(_portCombo.Text))
            {
                _portCombo.Text = config.Slcan.PortName;
            }
        }
        catch
        {
        }
    }

    private AppConfig BuildConfigFromForm()
    {
        return new AppConfig
        {
            Slcan = new SlcanConfig
            {
                PortName = _portCombo.Text,
                SerialBaudRate = ParseInteger(_serialBaudCombo.Text),
                CanBitRateKbps = ParseInteger(_bitRateCombo.Text),
                SetBitRateOnConnect = true,
                CommandTimeoutMs = (int)_timeoutNumeric.Value
            },
            Device = new DeviceConfig
            {
                CanId = (int)_canIdNumeric.Value,
                ExpectResponse = true
            }
        };
    }

    private async Task SaveConfigAsync()
    {
        try
        {
            var config = BuildConfigFromForm();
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
        if (_busy || _client is not null)
        {
            return;
        }

        try
        {
            _busy = true;
            SetActionState();

            var config = BuildConfigFromForm();
            config.Save(_configPath);

            _transport = new SlcanTransport(config.Slcan);
            _transport.TraceReceived += TransportOnTraceReceived;
            await _transport.OpenAsync(CancellationToken.None);
            _client = new MksServoClient(_transport, config.Device, TimeSpan.FromMilliseconds(config.Slcan.CommandTimeoutMs));
            _connectionLabel.Text = $"Connected to {config.Slcan.PortName}";
            AppendLog($"Connected: port={config.Slcan.PortName}, bitrate={config.Slcan.CanBitRateKbps}kbps, canId=0x{config.Device.CanId:X3}");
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
            _client = null;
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
            _client = null;
            _connectionLabel.Text = "Disconnected";
            AppendLog("Disconnected");
        }
        finally
        {
            _busy = false;
            SetActionState();
        }
    }

    private async Task RunClientActionAsync(string name, Func<MksServoClient, CancellationToken, Task> action)
    {
        if (_busy)
        {
            return;
        }

        if (_client is null)
        {
            AppendLog("Not connected");
            return;
        }

        try
        {
            _busy = true;
            SetActionState();
            AppendLog($"{name}...");
            await action(_client, CancellationToken.None);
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

    private async Task RunDiagnosticActionAsync(string name, Func<CancellationToken, Task> action)
    {
        if (_busy)
        {
            return;
        }

        if (_transport is null || _client is null)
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

    private async Task PingCurrentIdAsync(CancellationToken cancellationToken)
    {
        EnsureConnected();

        var canId = (int)_canIdNumeric.Value;
        try
        {
            var speed = await _client!.ReadSpeedAsync(cancellationToken);
            SetDiagnosticSummary(
                $"Current ID 0x{canId:X3} replied.{Environment.NewLine}{Environment.NewLine}" +
                $"CAN communication is working at this ID.{Environment.NewLine}" +
                $"Latest speed reply: {speed} RPM.");
        }
        catch (TimeoutException)
        {
            SetDiagnosticSummary(
                $"Current ID 0x{canId:X3} did not reply.{Environment.NewLine}{Environment.NewLine}" +
                "This usually means the motor is on a different CAN ID, the bitrate is wrong, CanRSP is disabled, or wiring is incorrect." + Environment.NewLine +
                "Try Scan IDs 1-10 next.");
        }
    }

    private async Task ScanIdsAsync(CancellationToken cancellationToken)
    {
        EnsureConnected();

        var respondingIds = new List<int>();
        var timeout = TimeSpan.FromMilliseconds(Math.Min((int)_timeoutNumeric.Value, 300));

        for (var id = 1; id <= 10; id++)
        {
            var client = new MksServoClient(
                _transport!,
                new DeviceConfig
                {
                    CanId = id,
                    ExpectResponse = true
                },
                timeout);

            try
            {
                var en = await client.ReadEnStatusAsync(cancellationToken);
                respondingIds.Add(id);
                AppendLog($"Scan reply from ID 0x{id:X3}: EN={(en == 0 ? "Disabled" : "Enabled")}");
            }
            catch (TimeoutException)
            {
            }
        }

        var currentId = (int)_canIdNumeric.Value;
        if (respondingIds.Count == 0)
        {
            SetDiagnosticSummary(
                "ID scan found no replies on IDs 0x001 to 0x00A." + Environment.NewLine + Environment.NewLine +
                "If passive sniff also shows no traffic, the most likely causes are wrong bitrate, wiring, no motor power, or no motor traffic at all." + Environment.NewLine +
                "If passive sniff shows traffic but scan still finds nothing, CanRSP may be disabled or the motor may be on a different configuration.");
            return;
        }

        var idsText = string.Join(", ", respondingIds.Select(static id => $"0x{id:X3}"));
        if (respondingIds.Contains(currentId))
        {
            SetDiagnosticSummary(
                $"ID scan found replies at: {idsText}{Environment.NewLine}{Environment.NewLine}" +
                $"Your selected ID 0x{currentId:X3} is responding.{Environment.NewLine}" +
                "The problem is not a wrong ID.");
        }
        else
        {
            SetDiagnosticSummary(
                $"ID scan found replies at: {idsText}{Environment.NewLine}{Environment.NewLine}" +
                $"Your selected ID is 0x{currentId:X3}, but another ID replied.{Environment.NewLine}" +
                "This strongly suggests a wrong CAN ID setting.");
        }
    }

    private async Task SniffBusAsync(CancellationToken cancellationToken)
    {
        EnsureConnected();

        var frames = new List<CanFrame>();
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(3);
        while (DateTime.UtcNow < deadline)
        {
            var remaining = deadline - DateTime.UtcNow;
            var frame = await _transport!.ReceiveAsync(_ => true, remaining, cancellationToken);
            if (frame is null)
            {
                break;
            }

            frames.Add(frame);
        }

        if (frames.Count == 0)
        {
            SetDiagnosticSummary(
                "Passive sniff saw no CAN frames for 3 seconds." + Environment.NewLine + Environment.NewLine +
                "That means there is no visible traffic at the selected bitrate from this adapter." + Environment.NewLine +
                "Most likely causes:" + Environment.NewLine +
                "- wrong CAN bitrate" + Environment.NewLine +
                "- CAN_H/CAN_L/wiring issue" + Environment.NewLine +
                "- missing common ground" + Environment.NewLine +
                "- motor not powered or not transmitting");
            return;
        }

        var ids = string.Join(", ", frames.Select(static frame => $"0x{frame.Id:X3}").Distinct().OrderBy(static id => id));
        SetDiagnosticSummary(
            $"Passive sniff saw {frames.Count} CAN frame(s).{Environment.NewLine}{Environment.NewLine}" +
            $"Observed CAN IDs: {ids}{Environment.NewLine}" +
            "This means the adapter is receiving bus traffic at the selected bitrate." + Environment.NewLine +
            "If your current ID still does not reply, the most likely causes are wrong ID, CanRSP disabled, or motor configuration mismatch.");
    }

    private async Task SweepBitratesAsync(CancellationToken cancellationToken)
    {
        EnsureConnected();

        var originalConfig = BuildConfigFromForm();
        var bitrates = new[] { 125, 250, 500, 1000 };
        var results = new List<string>();
        var activeBitrates = new List<int>();

        foreach (var bitrate in bitrates)
        {
            AppendLog($"Testing CAN bitrate {bitrate} kbps...");
            await ReconnectWithBitrateAsync(bitrate, cancellationToken);
            await Task.Delay(150, cancellationToken);

            var deadline = DateTime.UtcNow + TimeSpan.FromMilliseconds(1200);
            var sawFrame = false;
            while (DateTime.UtcNow < deadline)
            {
                var frame = await _transport!.ReceiveAsync(_ => true, deadline - DateTime.UtcNow, cancellationToken);
                if (frame is null)
                {
                    break;
                }

                sawFrame = true;
            }

            results.Add($"- {bitrate} kbps: {(sawFrame ? "traffic seen" : "no traffic")}");
            if (sawFrame)
            {
                activeBitrates.Add(bitrate);
            }
        }

        await ReconnectWithBitrateAsync(originalConfig.Slcan.CanBitRateKbps, cancellationToken);
        _bitRateCombo.SelectedItem = originalConfig.Slcan.CanBitRateKbps.ToString();

        if (activeBitrates.Count == 0)
        {
            SetDiagnosticSummary(
                "Bitrate sweep saw no CAN traffic at 125, 250, 500, or 1000 kbps." + Environment.NewLine + Environment.NewLine +
                string.Join(Environment.NewLine, results) + Environment.NewLine + Environment.NewLine +
                "This strongly points to wiring, missing ground, no motor power, or no motor CAN traffic at all.");
            return;
        }

        SetDiagnosticSummary(
            "Bitrate sweep found visible CAN traffic." + Environment.NewLine + Environment.NewLine +
            string.Join(Environment.NewLine, results) + Environment.NewLine + Environment.NewLine +
            $"Most likely active bitrate(s): {string.Join(", ", activeBitrates.Select(static b => $"{b} kbps"))}" + Environment.NewLine +
            "If the traffic only appears at a bitrate different from your selected setting, that strongly suggests a CAN bitrate mismatch.");
    }

    private async Task ReconnectWithBitrateAsync(int canBitRateKbps, CancellationToken cancellationToken)
    {
        var config = BuildConfigFromForm();
        config = new AppConfig
        {
            Slcan = new SlcanConfig
            {
                PortName = config.Slcan.PortName,
                SerialBaudRate = config.Slcan.SerialBaudRate,
                CanBitRateKbps = canBitRateKbps,
                SetBitRateOnConnect = config.Slcan.SetBitRateOnConnect,
                CommandTimeoutMs = config.Slcan.CommandTimeoutMs
            },
            Device = new DeviceConfig
            {
                CanId = config.Device.CanId,
                ExpectResponse = config.Device.ExpectResponse
            }
        };

        if (_transport is not null)
        {
            _transport.TraceReceived -= TransportOnTraceReceived;
            await _transport.DisposeAsync();
        }

        _transport = new SlcanTransport(config.Slcan);
        _transport.TraceReceived += TransportOnTraceReceived;
        await _transport.OpenAsync(cancellationToken);
        _client = new MksServoClient(_transport, config.Device, TimeSpan.FromMilliseconds(config.Slcan.CommandTimeoutMs));
        _connectionLabel.Text = $"Connected to {config.Slcan.PortName}";
        AppendLog($"Diagnostic reconnect: port={config.Slcan.PortName}, bitrate={config.Slcan.CanBitRateKbps}kbps, canId=0x{config.Device.CanId:X3}");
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

    private void SetDiagnosticSummary(string text)
    {
        _diagnosticSummaryBox.Text = text;
    }

    private void EnsureConnected()
    {
        if (_transport is null || _client is null)
        {
            throw new InvalidOperationException("Not connected.");
        }
    }

    private void SetActionState()
    {
        var connected = _client is not null;
        _connectButton.Enabled = !_busy && !connected;
        _disconnectButton.Enabled = !_busy && connected;

        foreach (var control in new Control[]
                 {
                     _saveConfigButton, _refreshPortsButton, _readStatusButton, _readParamsButton,
                     _homeButton, _zeroButton, _releaseProtectionButton, _estopButton,
                     _setModeButton, _setCurrentButton, _runSpeedButton, _stopSpeedButton,
                     _moveRelAxisButton, _moveAbsAxisButton, _moveRelPulsesButton, _moveAbsPulsesButton,
                     _diagPingButton, _diagScanIdsButton, _diagSniffButton, _diagSweepBitratesButton, _diagClearTraceButton
                 })
        {
            control.Enabled = !_busy && (control == _saveConfigButton || control == _refreshPortsButton || connected);
        }
    }

    private void SetGridRows(DataGridView grid, IEnumerable<DecodedValue> values)
    {
        grid.Rows.Clear();
        foreach (var value in values)
        {
            grid.Rows.Add(value.Name, value.Value);
        }
    }

    private void LogReply(CommandReply? reply)
    {
        if (reply is null)
        {
            AppendLog("Command sent without reply");
            return;
        }

        var status = reply.Status is null ? "(none)" : reply.Status.Value.ToString();
        AppendLog($"Reply code=0x{reply.Code:X2}, status={status}, frame={reply.Frame}");
    }

    private void AppendLog(string message)
    {
        _logBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
    }

    private bool IsClockwise() => string.Equals(_directionCombo.SelectedItem?.ToString(), "CW", StringComparison.OrdinalIgnoreCase);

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

    private sealed record ModeItem(string Name, WorkMode Value)
    {
        public override string ToString() => Name;
    }
}
