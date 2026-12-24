// BaWaMI-modernized - Vibecoded remake of Robbi-985's (aka SomethingUnreal's) original BaWaMI (Basic Waveform MIDI Software Synthesizer).
// Copyright (C) 2026 GeniusPilot2016
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program. If not, see <https://www.gnu.org/licenses/>.

using Bawami.Engine;
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Bawami;

public sealed partial class OverrideWindow : Window
{
    private readonly Synth synth = null!;

    private readonly Border[] rowBorders = new Border[16];

    private readonly string[] fields =
    {
        "Reverb mix",
        "Chorus mix"
    };

    private readonly Slider[,] sliders = new Slider[16, 2];
    private readonly CheckBox[,] locks = new CheckBox[16, 2];

    private bool syncing;

    private readonly DispatcherTimer timer = new()
    {
        Interval = TimeSpan.FromMilliseconds(100)
    };

    // Visual Studio XAML Designer support.
    public OverrideWindow()
    {
        InitializeComponent();
    }

    public OverrideWindow(MainWindow owner, Synth synth, int channel)
        : this()
    {
        this.synth = synth;
        Owner = owner;

        clear.Click += (_, _) =>
        {
            synth.ClearOverrides();
            Refresh();
        };

        var rows = new[]
        {
            Channel1,
            Channel2,
            Channel3,
            Channel4,
            Channel5,
            Channel6,
            Channel7,
            Channel8,
            Channel9,
            Channel10,
            Channel11,
            Channel12,
            Channel13,
            Channel14,
            Channel15,
            Channel16
        };

        for (int i = 0; i < rows.Length; i++)
        {
            int row = i;
            var controls = rows[i];

            rowBorders[row] = controls.Frame;

            sliders[row, 0] = controls.ReverbValue;
            sliders[row, 1] = controls.ChorusValue;

            locks[row, 0] = controls.ReverbLock;
            locks[row, 1] = controls.ChorusLock;

            // Intercept mouse input before the Slider handles it.
            controls.PreviewMouseDown += (_, e) =>
            {
                HandleMouseDown(row, e);
            };

            for (int j = 0; j < 2; j++)
            {
                int col = j;

                var slider = sliders[row, col];
                var check = locks[row, col];

                slider.ValueChanged += (_, e) =>
                {
                    if (syncing)
                        return;

                    Change(
                        row,
                        col,
                        (int)Math.Round(e.NewValue)
                    );
                };

                check.Click += (_, _) =>
                {
                    if (syncing)
                        return;

                    if (check.IsChecked == true)
                    {
                        LockWithoutChanging(row, col);
                    }
                    else
                    {
                        Change(row, col, null);
                    }
                };

                // Keyboard accessibility.
                slider.PreviewKeyDown += (_, e) =>
                {
                    if (e.Key == Key.Space)
                    {
                        LockWithoutChanging(row, col);
                        e.Handled = true;
                    }
                    else if (e.Key == Key.Delete)
                    {
                        Change(row, col, null);
                        e.Handled = true;
                    }
                };
            }
        }

        Refresh();

        Loaded += (_, _) => Select(channel);

        timer.Tick += (_, _) => Refresh();
        timer.Start();

        Closed += (_, _) => timer.Stop();
    }

    // -------------------------------------------------------
    // Mouse input
    // -------------------------------------------------------

    // Catch Alt-click before the slider has a chance to move. Otherwise locking without changing is rather pointless!
    private void HandleMouseDown(
        int row,
        MouseButtonEventArgs e)
    {
        if (syncing)
            return;

        for (int col = 0; col < 2; col++)
        {
            var slider = sliders[row, col];

            if (!slider.IsMouseOver)
                continue;

            bool altPressed =
                (Keyboard.Modifiers & ModifierKeys.Alt) != 0;

            // Alt + left click:
            // Lock the current value without moving the slider.
            if (e.ChangedButton == MouseButton.Left && altPressed)
            {
                e.Handled = true;

                slider.Focus();

                LockWithoutChanging(row, col);

                return;
            }

            // Right click:
            // Release the override and follow MIDI again.
            if (e.ChangedButton == MouseButton.Right)
            {
                e.Handled = true;

                Change(row, col, null);

                return;
            }

            // Normal left clicks and dragging are handled
            // by the Slider itself.
        }
    }

    // -------------------------------------------------------
    // Lock current value without changing it
    // -------------------------------------------------------

    // For an all-channel lock, keep each channel at its own present value.
    private void LockWithoutChanging(int row, int col)
    {
        if (syncing)
            return;

        var state = synth.Snapshot(false);

        bool applyAll =
            all.IsChecked == true ||
            (Keyboard.Modifiers & ModifierKeys.Shift) != 0;

        for (int i = 0; i < 16; i++)
        {
            if (i != row && !applyAll)
                continue;

            var channel = state[i];
            var currentOverride = channel.Override;

            // Preserve each channel's individual current value.
            int currentValue = col == 0
                ? channel.Reverb
                : channel.Chorus;

            // Preserve an existing override if already locked.
            currentValue =
                Get(currentOverride, col) ?? currentValue;

            currentValue = Math.Clamp(currentValue, 0, 127);

            synth.SetOverride(
                i,
                Set(currentOverride, col, currentValue)
            );
        }

        Refresh();
    }

    // -------------------------------------------------------
    // Override helpers
    // -------------------------------------------------------

    private static int? Get(ChannelOverride o, int col)
    {
        return col == 0
            ? o.Reverb
            : o.Chorus;
    }

    private static ChannelOverride Set(
        ChannelOverride o,
        int col,
        int? value)
    {
        return col == 0
            ? o with { Reverb = value }
            : o with { Chorus = value };
    }

    private void Change(int row, int col, int? value)
    {
        if (syncing)
            return;

        if (value.HasValue)
        {
            value = Math.Clamp(value.Value, 0, 127);
        }

        var state = synth.Overrides();

        bool applyAll =
            all.IsChecked == true ||
            (Keyboard.Modifiers & ModifierKeys.Shift) != 0;

        for (int i = 0; i < 16; i++)
        {
            if (i != row && !applyAll)
                continue;

            synth.SetOverride(
                i,
                Set(state[i], col, value)
            );
        }

        Refresh();
    }

    // -------------------------------------------------------
    // Refresh slider values and lock states
    // -------------------------------------------------------

    private void Refresh()
    {
        if (syncing)
            return;

        syncing = true;

        try
        {
            var state = synth.Snapshot(false);

            for (int i = 0; i < 16; i++)
            {
                var channel = state[i];

                for (int j = 0; j < 2; j++)
                {
                    var slider = sliders[i, j];
                    var check = locks[i, j];

                    int? lockedValue = Get(channel.Override, j);

                    int liveValue = j == 0
                        ? channel.Reverb
                        : channel.Chorus;

                    int displayValue = Math.Clamp(
                        lockedValue ?? liveValue,
                        0,
                        127
                    );

                    bool isLocked = lockedValue.HasValue;

                    // Updates the existing XAML Tag binding.
                    check.IsChecked = isLocked;

                    if (slider.Value != displayValue)
                    {
                        slider.Value = displayValue;
                    }

                    var title = $"{Localization.T(fields[j])}: {displayValue}";
                    slider.ToolTip = isLocked
                        ? $"{title} ({Localization.T("Locked")})\n" +
                          Localization.T("Right-click to unlock.") + "\n" +
                          Localization.T("Shift + right-click to unlock all channels.")
                        : title + "\n" + Localization.T("Drag to override.") + "\n" +
                          Localization.T("(Alt-click to lock without changing.)").Trim('(', ')') + "\n" +
                          Localization.T("Shift + Alt-click to lock all channels.");
                }
            }
        }
        finally
        {
            syncing = false;
        }
    }

    // -------------------------------------------------------
    // Channel selection
    // -------------------------------------------------------

    public void Select(int ch)
    {
        if (ch < 0 || ch >= 16)
            return;

        rowBorders[ch].BringIntoView();
    }

    // -------------------------------------------------------
    // Native window appearance
    // -------------------------------------------------------

    private const int DwmwaBorderColor = 34;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaTextColor = 36;

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(
        IntPtr hwnd,
        int attr,
        ref int attrValue,
        int attrSize);

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ApplyNativeWindowColors();
    }

    private void ApplyNativeWindowColors()
    {
        var handle = new WindowInteropHelper(this).Handle;

        int black = 0x00000000;
        int white = 0x00FFFFFF;

        DwmSetWindowAttribute(
            handle,
            DwmwaBorderColor,
            ref black,
            sizeof(int));

        DwmSetWindowAttribute(
            handle,
            DwmwaCaptionColor,
            ref black,
            sizeof(int));

        DwmSetWindowAttribute(
            handle,
            DwmwaTextColor,
            ref white,
            sizeof(int));
    }
}