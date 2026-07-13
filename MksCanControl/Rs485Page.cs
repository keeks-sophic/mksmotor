using System.IO.Ports;
using System.Windows.Forms;

namespace MksCanControl;
// mks controller


public sealed class Rs485Page : UserControl
{
    private readonly string _configPath;
    private readonly ComboBox _portCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox _serialBaudCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly NumericUpDown _addressNumeric = new() { Minimum = 0, Maximum = 255, Hexadecimal = true, Width = 90 };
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
    private readonly Button _diagScanAddressButton = new() { Text = "Scan Addr 1-16", AutoSize = true };
    private readonly Button _diagScanBaudButton = new() { Text = "Scan Baud", AutoSize = true };

    private readonly DataGridView _statusGrid = CreateGrid();
    private readonly DataGridView _parameterGrid = CreateGrid();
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
    private readonly TextBox _diagnosticSummaryBox = new()
    {
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Vertical,
        Dock = DockStyle.Fill
    };

    private Rs485SerialTransport? _transport;
    private Rs485ServoClient? _client;
    private bool _busy;

    public Rs485Page(string configPath)
    {
        _configPath = configPath;
        Dock = DockStyle.Fill;

        _serialBaudCombo.Items.AddRange(["9600", "19200", "38400", "57600", "115200", "256000"]);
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
            RowCount = 6,
            Padding = new Padding(8)
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 40));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 28));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 32));

        root.Controls.Add(BuildConnectionPanel(), 0, 0);
        root.Controls.Add(BuildActionPanel(), 0, 1);
        root.Controls.Add(BuildMotionPanel(), 0, 2);
        root.Controls.Add(BuildDataPanel(), 0, 3);
        root.Controls.Add(BuildDiagnosticsPanel(), 0, 4);
        root.Controls.Add(BuildTraceAndLogPanel(), 0, 5);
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
        panel.Controls.Add(new Label { Text = "Slave Addr", AutoSize = true, Margin = new Padding(12, 8, 3, 3) });
        panel.Controls.Add(_addressNumeric);
        panel.Controls.Add(new Label { Text = "Timeout ms", AutoSize = true, Margin = new Padding(12, 8, 3, 3) });
        panel.Controls.Add(_timeoutNumeric);
        panel.Controls.Add(_saveConfigButton);
        panel.Controls.Add(_connectButton);
        panel.Controls.Add(_disconnectButton);
        panel.Controls.Add(new Label { Text = "State:", AutoSize = true, Margin = new Padding(12, 8, 3, 3) });
        panel.Controls.Add(_connectionLabel);
        return WrapGroup("RS485 Connection", panel);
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
        return WrapGroup("RS485 Actions", panel);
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
        return WrapGroup("RS485 Motion", layout);
    }

    private Control BuildDataPanel()
    {
        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            SplitterDistance = 520
        };
        split.Panel1.Controls.Add(WrapGroup("RS485 Live Status", _statusGrid));
        split.Panel2.Controls.Add(WrapGroup("RS485 Decoded Parameters", _parameterGrid));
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
        buttonRow.Controls.Add(_diagScanAddressButton);
        buttonRow.Controls.Add(_diagScanBaudButton);

        layout.Controls.Add(buttonRow, 0, 0);
        layout.Controls.Add(WrapGroup("RS485 Diagnostic Summary", _diagnosticSummaryBox), 0, 1);
        var group = WrapGroup("RS485 Diagnostics", layout);
        group.MinimumSize = new Size(0, 160);
        return group;
    }

    private Control BuildTraceAndLogPanel()
    {
        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            SplitterDistance = 520
        };
        split.Panel1.Controls.Add(WrapGroup("RS485 Log", _logBox));
        split.Panel2.Controls.Add(WrapGroup("Raw RS485 Trace", _traceBox));
        return split;
    }

    private void WireEvents()
    {
        _refreshPortsButton.Click += (_, _) => RefreshPortList();
        _saveConfigButton.Click += async (_, _) => await SaveConfigAsync();
        _connectButton.Click += async (_, _) => await ConnectAsync();
        _disconnectButton.Click += async (_, _) => await DisconnectAsync();

        _readStatusButton.Click += async (_, _) => await RunClientActionAsync("Read status", async (client, token) =>
        {
            SetGridRows(_statusGrid, await Rs485ParameterReader.ReadStatusAsync(client, token));
        });

        _readParamsButton.Click += async (_, _) => await RunClientActionAsync("Read parameters", async (client, token) =>
        {
            SetGridRows(_parameterGrid, await Rs485ParameterReader.ReadFriendlyParametersAsync(client, token));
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

        _diagScanAddressButton.Click += async (_, _) => await RunDiagnosticActionAsync("Address scan", ScanAddressesAsync);
        _diagScanBaudButton.Click += async (_, _) => await RunDiagnosticActionAsync("Baud scan", ScanBaudsAsync);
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
        _addressNumeric.Value = config.Rs485Device.SlaveAddress;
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
            Rs485Device = new Rs485DeviceConfig
            {
                SlaveAddress = (int)_addressNumeric.Value,
                ExpectResponse = true
            }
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
        if (_busy || _client is not null)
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
            _client = new Rs485ServoClient(_transport, config.Rs485Device, TimeSpan.FromMilliseconds(config.Rs485.CommandTimeoutMs));
            _connectionLabel.Text = $"Connected to {config.Rs485.PortName}";
            AppendLog($"Connected: port={config.Rs485.PortName}, baud={config.Rs485.SerialBaudRate}, addr=0x{config.Rs485Device.SlaveAddress:X2}");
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

    private async Task RunClientActionAsync(string name, Func<Rs485ServoClient, CancellationToken, Task> action)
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

    private async Task ScanAddressesAsync(CancellationToken cancellationToken)
    {
        EnsureConnected();

        var respondingAddresses = new List<int>();
        var timeout = TimeSpan.FromMilliseconds(Math.Min((int)_timeoutNumeric.Value, 300));

        for (var address = 1; address <= 16; address++)
        {
            var client = new Rs485ServoClient(
                _transport!,
                new Rs485DeviceConfig
                {
                    SlaveAddress = address,
                    ExpectResponse = true
                },
                timeout);

            try
            {
                var status = await client.ReadAllStatusAsync(cancellationToken);
                respondingAddresses.Add(address);
                AppendLog($"Address scan reply from 0x{address:X2}: status=0x{status[3]:X2}");
            }
            catch (TimeoutException)
            {
            }
        }

        var currentAddress = (int)_addressNumeric.Value;
        if (respondingAddresses.Count == 0)
        {
            SetDiagnosticSummary(
                "Address scan found no replies on slave addresses 0x01 to 0x10." + Environment.NewLine + Environment.NewLine +
                "If baud scan also finds nothing, the most likely causes are wrong UART baud, A/B wiring issue, missing ground, or no motor power." + Environment.NewLine +
                "If baud scan finds a working baud but address scan still finds nothing, the motor may use an address above 0x10.");
            return;
        }

        var text = string.Join(", ", respondingAddresses.Select(static a => $"0x{a:X2}"));
        if (respondingAddresses.Contains(currentAddress))
        {
            SetDiagnosticSummary(
                $"Address scan found replies at: {text}{Environment.NewLine}{Environment.NewLine}" +
                $"Your selected slave address 0x{currentAddress:X2} is responding." + Environment.NewLine +
                "The problem is not a wrong RS485 address.");
        }
        else
        {
            SetDiagnosticSummary(
                $"Address scan found replies at: {text}{Environment.NewLine}{Environment.NewLine}" +
                $"Your selected slave address is 0x{currentAddress:X2}, but another address replied." + Environment.NewLine +
                "This strongly suggests the motor is on a different RS485 slave address.");
        }
    }

    private async Task ScanBaudsAsync(CancellationToken cancellationToken)
    {
        EnsureConnected();

        var originalBaud = ParseInteger(_serialBaudCombo.Text);
        var originalAddress = (int)_addressNumeric.Value;
        var bauds = new[] { 9600, 19200, 38400, 57600, 115200, 256000 };
        var results = new List<string>();
        var workingBauds = new List<int>();

        foreach (var baud in bauds)
        {
            AppendLog($"Testing RS485 baud {baud}...");
            await ReconnectWithSettingsAsync(baud, originalAddress, cancellationToken);

            try
            {
                var client = new Rs485ServoClient(
                    _transport!,
                    new Rs485DeviceConfig
                    {
                        SlaveAddress = originalAddress,
                        ExpectResponse = true
                    },
                    TimeSpan.FromMilliseconds(Math.Min((int)_timeoutNumeric.Value, 300)));

                await client.ReadAllStatusAsync(cancellationToken);
                results.Add($"- {baud}: reply seen");
                workingBauds.Add(baud);
            }
            catch (TimeoutException)
            {
                results.Add($"- {baud}: no reply");
            }
        }

        await ReconnectWithSettingsAsync(originalBaud, originalAddress, cancellationToken);
        _serialBaudCombo.SelectedItem = originalBaud.ToString();

        if (workingBauds.Count == 0)
        {
            SetDiagnosticSummary(
                "Baud scan found no replies at 9600, 19200, 38400, 57600, 115200, or 256000." + Environment.NewLine + Environment.NewLine +
                string.Join(Environment.NewLine, results) + Environment.NewLine + Environment.NewLine +
                "This strongly points to A/B wiring, missing common ground, no motor power, or the wrong slave address.");
            return;
        }

        SetDiagnosticSummary(
            "Baud scan found visible replies." + Environment.NewLine + Environment.NewLine +
            string.Join(Environment.NewLine, results) + Environment.NewLine + Environment.NewLine +
            $"Most likely working baud(s): {string.Join(", ", workingBauds)}" + Environment.NewLine +
            "If replies only appear at a baud different from your selected value, that strongly suggests an RS485 baud mismatch.");
    }

    private async Task ReconnectWithSettingsAsync(int serialBaudRate, int slaveAddress, CancellationToken cancellationToken)
    {
        var config = BuildMergedConfig();
        config = new AppConfig
        {
            Slcan = config.Slcan,
            Device = config.Device,
            Rs485 = new Rs485Config
            {
                PortName = config.Rs485.PortName,
                SerialBaudRate = serialBaudRate,
                CommandTimeoutMs = config.Rs485.CommandTimeoutMs
            },
            Rs485Device = new Rs485DeviceConfig
            {
                SlaveAddress = slaveAddress,
                ExpectResponse = config.Rs485Device.ExpectResponse
            }
        };

        if (_transport is not null)
        {
            _transport.TraceReceived -= TransportOnTraceReceived;
            await _transport.DisposeAsync();
        }

        _transport = new Rs485SerialTransport(config.Rs485);
        _transport.TraceReceived += TransportOnTraceReceived;
        await _transport.OpenAsync(cancellationToken);
        _client = new Rs485ServoClient(_transport, config.Rs485Device, TimeSpan.FromMilliseconds(config.Rs485.CommandTimeoutMs));
        _connectionLabel.Text = $"Connected to {config.Rs485.PortName}";
        AppendLog($"Diagnostic reconnect: port={config.Rs485.PortName}, baud={config.Rs485.SerialBaudRate}, addr=0x{config.Rs485Device.SlaveAddress:X2}");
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
        _diagnosticSummaryBox.SelectionStart = 0;
        _diagnosticSummaryBox.ScrollToCaret();

        var flattened = text
            .Replace(Environment.NewLine + Environment.NewLine, " | ", StringComparison.Ordinal)
            .Replace(Environment.NewLine, " | ", StringComparison.Ordinal);
        AppendLog($"Diagnostic summary: {flattened}");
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
                     _diagScanAddressButton, _diagScanBaudButton
                 })
        {
            control.Enabled = !_busy && (control == _saveConfigButton || control == _refreshPortsButton || connected);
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

    private static void SetGridRows(DataGridView grid, IEnumerable<DecodedValue> values)
    {
        grid.Rows.Clear();
        foreach (var value in values)
        {
            grid.Rows.Add(value.Name, value.Value);
        }
    }

    private void LogReply(Rs485CommandReply? reply)
    {
        if (reply is null)
        {
            AppendLog("Command sent without reply");
            return;
        }

        var status = reply.Status is null ? "(none)" : reply.Status.Value.ToString();
        AppendLog($"Reply code=0x{reply.Code:X2}, status={status}, packet={reply.Hex}");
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
