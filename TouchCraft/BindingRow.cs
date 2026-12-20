namespace TouchCraft;

internal sealed class Option
{
    public string Text;
    public string Tag;
    public Option(string text, string tag) { Text = text; Tag = tag; }
    public override string ToString() => Text;
}

/// <summary>One editable trigger row: action picker plus the parameters for that action.</summary>
internal sealed class BindingRow : Panel
{
    private readonly SettingsForm _owner;
    public readonly TriggerInfo Info;
    private readonly ComboBox _combo;
    private readonly Label _hint;
    private readonly NumericUpDown _step;
    private readonly NumericUpDown _amount;
    private readonly Label _stepUnit;
    private readonly Label _amountUnit;
    private readonly TextBox _param;
    private readonly TextBox _args;
    private readonly Label _argsLabel;
    private readonly TextBox _upKeys;
    private readonly TextBox _downKeys;
    private readonly Label _upLabel;
    private readonly Label _downLabel;
    private readonly Panel _separator;
    private readonly List<Option> _options = new List<Option>();
    private bool _syncing;

    public BindingRow(SettingsForm owner, TriggerInfo info, int width)
    {
        _owner = owner;
        Info = info;
        Width = width;
        Height = 62;
        BackColor = Color.White;

        Controls.Add(new Label
        {
            Text = info.Label, AutoSize = true, Location = new Point(2, 3),
            Font = owner._fontBold, ForeColor = SettingsForm.Ink, BackColor = Color.White,
        });
        _hint = new Label
        {
            Text = info.Hint, AutoSize = true, Location = new Point(2, 22),
            Font = owner._fontSmall, ForeColor = SettingsForm.Muted, BackColor = Color.White,
        };
        Controls.Add(_hint);

        _combo = new WheelSafeComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Font = owner._fontNormal,
            Location = new Point(250, 2), Width = width - 256, BackColor = Color.White,
        };
        Controls.Add(_combo);

        if (info.Continuous)
        {
            _step = new WheelSafeNumericUpDown
            {
                DecimalPlaces = 1, Increment = 0.5m, Minimum = 0.5m, Maximum = 20m,
                Location = new Point(250, 31), Width = 58, Font = owner._fontNormal, BorderStyle = BorderStyle.FixedSingle,
            };
            _stepUnit = new Label { Text = "mm/档", AutoSize = true, Location = new Point(312, 36), Font = owner._fontSmall, ForeColor = SettingsForm.Muted, BackColor = Color.White };
            _amount = new WheelSafeNumericUpDown
            {
                DecimalPlaces = 0, Increment = 1m, Minimum = 1m, Maximum = 50m,
                Location = new Point(364, 31), Width = 48, Font = owner._fontNormal, BorderStyle = BorderStyle.FixedSingle,
            };
            _amountUnit = new Label { Text = "次/档", AutoSize = true, Location = new Point(416, 36), Font = owner._fontSmall, ForeColor = SettingsForm.Muted, BackColor = Color.White };
            Controls.Add(_step);
            Controls.Add(_stepUnit);
            Controls.Add(_amount);
            Controls.Add(_amountUnit);
            _step.ValueChanged += (s, e) => OnParamEdited();
            _amount.ValueChanged += (s, e) => OnParamEdited();

            // Custom continuous action: two editable shortcut fields (shown only for target=custom).
            _upLabel = new Label { Text = "上滑 / 右滑按键", AutoSize = true, Location = new Point(250, 52), Font = owner._fontSmall, ForeColor = SettingsForm.Muted, BackColor = Color.White, Visible = false };
            _upKeys = new TextBox
            {
                Location = new Point(250, 70), Width = 136, Font = owner._fontNormal, BorderStyle = BorderStyle.FixedSingle,
                PlaceholderText = "如 volume_up", Visible = false,
            };
            _downLabel = new Label { Text = "下滑 / 左滑按键", AutoSize = true, Location = new Point(394, 52), Font = owner._fontSmall, ForeColor = SettingsForm.Muted, BackColor = Color.White, Visible = false };
            _downKeys = new TextBox
            {
                Location = new Point(394, 70), Width = 140, Font = owner._fontNormal, BorderStyle = BorderStyle.FixedSingle,
                PlaceholderText = "如 volume_down", Visible = false,
            };
            _upKeys.TextChanged += (s, e) => OnParamEdited();
            _downKeys.TextChanged += (s, e) => OnParamEdited();
            Controls.Add(_upLabel);
            Controls.Add(_upKeys);
            Controls.Add(_downLabel);
            Controls.Add(_downKeys);
        }
        else
        {
            _param = new TextBox
            {
                Location = new Point(250, 31), Width = width - 256, Font = owner._fontNormal,
                BorderStyle = BorderStyle.FixedSingle, Visible = false,
            };
            _param.TextChanged += (s, e) => OnParamEdited();
            Controls.Add(_param);

            // Run action: command on the first line, optional arguments on a second line.
            _argsLabel = new Label { Text = "参数", AutoSize = true, Location = new Point(250, 60), Font = owner._fontSmall, ForeColor = SettingsForm.Muted, BackColor = Color.White, Visible = false };
            _args = new TextBox
            {
                Location = new Point(288, 56), Width = width - 294, Font = owner._fontNormal,
                BorderStyle = BorderStyle.FixedSingle, PlaceholderText = "可选，如 C:\\note.txt 或 https://…", Visible = false,
            };
            _args.TextChanged += (s, e) => OnParamEdited();
            Controls.Add(_argsLabel);
            Controls.Add(_args);
        }

        _combo.SelectedIndexChanged += (s, e) => OnComboChanged();
        _separator = new Panel { Location = new Point(0, 60), Size = new Size(width, 1), BackColor = Color.FromArgb(241, 245, 249) };
        Controls.Add(_separator);
    }

    private Binding CurrentBinding()
    {
        Binding b;
        if (_owner._cfg != null && _owner._cfg.Bindings.TryGetValue(Info.Id, out b) && b != null) return b;
        return Binding.None();
    }

    private string TagFor(Binding b)
    {
        if (b == null || b.IsNone) return "none";
        if (Info.Continuous)
            return b.Type == "adjust" ? "adjust:" + b.Target : "__advanced__";
        switch (b.Type)
        {
            case "preset": return "preset:" + b.Name;
            case "keys": return "keys";
            case "run": return "run";
            default: return "__advanced__";
        }
    }

    private static Binding CreateForTag(string tag, Binding old)
    {
        if (tag == "none") return Binding.None();
        if (tag == "keys") return Binding.Chord(old != null && old.Type == "keys" ? old.Keys : "");
        if (tag == "run") return Binding.Run(old != null && old.Type == "run" ? old.Command : "");
        if (tag.StartsWith("preset:", StringComparison.Ordinal))
            return Binding.Preset(tag.Substring("preset:".Length));
        if (tag.StartsWith("adjust:", StringComparison.Ordinal))
        {
            string target = tag.Substring("adjust:".Length);
            double step = target == "seek" ? 4.0 : 2.5;
            double amount = target == "volume" ? 2 : target == "brightness" ? 4 : 1;
            var b = Binding.Adjust(target, step, amount);
            if (old != null) { b.Up = old.Up ?? ""; b.Down = old.Down ?? ""; }
            return b;
        }
        return Binding.None();
    }

    /// <summary>Rebuild the option list and controls from the current owner config.</summary>
    public void LoadFromConfig()
    {
        if (_owner._cfg == null) return;
        _syncing = true;
        try
        {
            Binding b = CurrentBinding();
            string tag = TagFor(b);
            _options.Clear();
            if (Info.Continuous)
            {
                _options.Add(new Option("未设置", "none"));
                _options.Add(new Option("自定义按键对…", "adjust:custom"));
                _options.Add(new Option("调音量（上滑增大）", "adjust:volume"));
                _options.Add(new Option("调亮度（上滑增亮）", "adjust:brightness"));
                _options.Add(new Option("视频进度（右滑前进）", "adjust:seek"));
            }
            else
            {
                _options.Add(new Option("未设置", "none"));
                _options.Add(new Option("自定义快捷键…", "keys"));
                _options.Add(new Option("运行程序 / 打开文件…", "run"));
                foreach (var p in Catalog.Presets) _options.Add(new Option(p.Label, "preset:" + p.Id));
            }

            bool found = _options.Exists(o => o.Tag == tag);
            if (!found)
            {
                if (tag == "__advanced__")
                    _options.Add(new Option("高级配置：" + Catalog.Describe(b), tag));
                else if (tag.StartsWith("preset:", StringComparison.Ordinal))
                    _options.Add(new Option("预设：" + tag.Substring("preset:".Length), tag));
                else
                    _options.Add(new Option("高级配置：" + Catalog.Describe(b), "__advanced__"));
            }

            _combo.Items.Clear();
            foreach (var o in _options) _combo.Items.Add(o);
            int idx = _options.FindIndex(o => o.Tag == tag);
            _combo.SelectedIndex = idx >= 0 ? idx : 0;
            ApplyParamsToUi(b);
        }
        finally
        {
            _syncing = false;
        }
    }

    private void ApplyParamsToUi(Binding b)
    {
        if (Info.Continuous)
        {
            bool adj = b != null && b.Type == "adjust";
            bool custom = adj && b.Target == "custom";
            _step.Enabled = adj;
            _amount.Visible = !custom;
            _amountUnit.Visible = !custom;
            _amount.Enabled = adj && !custom;
            _upKeys.Visible = custom;
            _downKeys.Visible = custom;
            _upLabel.Visible = custom;
            _downLabel.Visible = custom;
            if (adj)
            {
                _step.Value = ClampDecimal((decimal)b.StepMm, _step.Minimum, _step.Maximum);
                _amount.Value = ClampDecimal((decimal)b.Amount, _amount.Minimum, _amount.Maximum);
                _stepUnit.Text = "mm/档";
                _amountUnit.Text = b.Target == "brightness" ? "%/档" : b.Target == "custom" ? "" : "次/档";
                _upKeys.Text = b.Up ?? "";
                _downKeys.Text = b.Down ?? "";
                _hint.Text = custom ? "自定义按键对：上/右滑键、下/左滑键" : Info.Hint;
            }
            else
            {
                _stepUnit.Text = "mm/档";
                _amountUnit.Text = "";
                _hint.Text = Info.Hint;
            }
            UpdateRowLayout(custom ? 104 : 62);
        }
        else
        {
            bool keys = b != null && b.Type == "keys";
            bool run = b != null && b.Type == "run";
            _param.Visible = keys || run;
            _args.Visible = run;
            _argsLabel.Visible = run;
            if (keys)
            {
                _param.Text = b.Keys ?? "";
                _param.PlaceholderText = "如 ctrl+alt+t、win+e";
                _args.Text = "";
            }
            else if (run)
            {
                string cmd = b.Command ?? "";
                string args = b.Args ?? "";
                if (string.IsNullOrEmpty(args))
                {
                    int bar = cmd.IndexOf('|');
                    if (bar >= 0) { args = cmd.Substring(bar + 1).Trim(); cmd = cmd.Substring(0, bar).Trim(); }
                }
                _param.Text = cmd;
                _args.Text = args;
                _param.PlaceholderText = "程序、文件或 URL（如 notepad.exe）";
            }
            else
            {
                _param.Text = "";
                _args.Text = "";
            }
            _hint.Text = Info.Hint;
            UpdateRowLayout(run ? 96 : 62);
        }
    }

    private void UpdateRowLayout(int desiredHeight)
    {
        // Layout constants are in 96-DPI units; SettingsForm scales controls explicitly for the
        // current DPI, so dynamic row heights must be scaled the same way.
        float s = _owner.UiScale;
        int physicalHeight = (int)Math.Round(desiredHeight * s);
        if (_separator != null) _separator.Location = new Point(0, (int)Math.Round((desiredHeight - 2) * s));
        if (Height != physicalHeight)
        {
            Height = physicalHeight;
            _owner.RelayoutRows();
        }
    }

    private static decimal ClampDecimal(decimal v, decimal min, decimal max) => v < min ? min : (v > max ? max : v);

    private void OnComboChanged()
    {
        if (_syncing) return;
        var opt = _combo.SelectedItem as Option;
        if (opt == null || opt.Tag == "__advanced__") return;

        Binding old = CurrentBinding();
        Binding nb = CreateForTag(opt.Tag, old);
        _owner._cfg.Bindings[Info.Id] = nb;

        _syncing = true;
        try { ApplyParamsToUi(nb); }
        finally { _syncing = false; }
        _owner.CommitFromRow();
    }

    private void OnParamEdited()
    {
        if (_syncing) return;
        Binding b = CurrentBinding();
        if (Info.Continuous)
        {
            if (b.Type != "adjust") return;
            b.StepMm = (double)_step.Value;
            b.Amount = (double)_amount.Value;
            if (b.Target == "custom")
            {
                b.Up = (_upKeys.Text ?? "").Trim();
                b.Down = (_downKeys.Text ?? "").Trim();
            }
        }
        else
        {
            if (_param == null || !_param.Visible) return;
            if (b.Type == "keys") b.Keys = _param.Text.Trim();
            else if (b.Type == "run")
            {
                b.Command = _param.Text.Trim();
                b.Args = (_args.Text ?? "").Trim();
            }
            else return;
        }
        _owner.CommitFromRow();
    }
}
