// SPDX-License-Identifier: BSD-2-Clause

using ClassicUO.Game.Data;
using ClassicUO.Game.Managers;
using ClassicUO.Game.Scenes;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Input;
using ClassicUO.Network;
using ClassicUO.Renderer;
using ClassicUO.Resources;
using Microsoft.Xna.Framework;
using SDL3;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using Sanctuary;

namespace ClassicUO.Game.UI.Gumps
{
    internal class StandardSkillsGump : Gump
    {
        private const int _diffY = 22;

        private readonly ScrollArea _area;
        private readonly GumpPic _bottomComment;
        private readonly GumpPic _bottomLine;
        private readonly DataBox _container;
        private readonly GumpPic _gumpPic;
        private readonly HitBox _hitBox;
        private bool _isMinimized;
        private readonly ExpandableScroll _scrollArea;

        private readonly List<SkillsGroupControl> _skillsControl = new List<SkillsGroupControl>();
        private readonly Label _skillsLabelSum;

        public StandardSkillsGump(World world) : base(world, 0, 0)
        {
            AcceptMouseInput = false;
            CanMove = true;
            CanCloseWithRightClick = true;

            Height = 430;

            Add(_gumpPic = new GumpPic(160, 0, 0x82D, 0));
            _gumpPic.MouseDoubleClick += _picBase_MouseDoubleClick;

            _scrollArea = new ExpandableScroll(0, _diffY, Height, 0x1F40)
            {
                AcceptMouseInput = true
            };

            Add(_scrollArea);
            Add(new Label("SKILLS", false, 0x0386, font: 6) { X = 145, Y = 34 });

            Add(new GumpPic(50, 35 + _diffY, 0x082B, 0));
            Add(_bottomLine = new GumpPic(50, Height - 98, 0x082B, 0));
            Add(_bottomComment = new GumpPic(25, Height - 85, 0x0836, 0));

            _area = new ScrollArea
            (
                22,
                45 + _diffY + _bottomLine.Height - 10,
                _scrollArea.Width - 14,
                _scrollArea.Height - (83 + _diffY),
                false
            ) { AcceptMouseInput = true, CanMove = true };

            Add(_area);

            _container = new DataBox(0, 0, 1, 1);
            _container.WantUpdateSize = true;
            _container.AcceptMouseInput = true;
            _container.CanMove = true;

            _area.Add(_container);

            Add
            (
                _skillsLabelSum = new Label
                (
                    World.Player.Skills.Where(s => TradeSkills.Includes(s.Index)).Sum(s => s.Value).ToString("F1"),
                    false,
                    600,
                    0,
                    3
                ) { X = _bottomComment.X + _bottomComment.Width + 5, Y = _bottomComment.Y - 5 }
            );

            Add
            (
                _checkReal = new Checkbox
                (
                    0x938,
                    0x939,
                    ResGumps.ShowReal,
                    1,
                    0x0386,
                    false
                ) { X = 185, Y = Height - 58 }
            );

            Add
            (
                _checkCaps = new Checkbox
                (
                    0x938,
                    0x939,
                    ResGumps.ShowCaps,
                    1,
                    0x0386,
                    false
                ) { X = 185, Y = Height - 45 }
            );

            _checkReal.ValueChanged += UpdateSkillsValues;
            _checkCaps.ValueChanged += UpdateSkillsValues;


            LoadSkills();

            _hitBox = new HitBox(160, 0, 23, 24);
            Add(_hitBox);
            _hitBox.MouseUp += _hitBox_MouseUp;

            _container.ReArrangeChildren();
        }

        public override GumpType GumpType => GumpType.SkillMenu;

        public bool IsMinimized
        {
            get => _isMinimized;
            set
            {
                if (_isMinimized != value)
                {
                    _isMinimized = value;

                    _gumpPic.Graphic = value ? (ushort) 0x839 : (ushort) 0x82D;

                    if (value)
                    {
                        _gumpPic.X = 0;
                    }
                    else
                    {
                        _gumpPic.X = 160;
                    }

                    foreach (Control c in Children)
                    {
                        c.IsVisible = !value;
                    }

                    _gumpPic.IsVisible = true;
                    WantUpdateSize = true;

                    _container.WantUpdateSize = true;
                    _container.ReArrangeChildren();
                }
            }
        }

        internal Checkbox _checkReal, _checkCaps;


        private void _picBase_MouseDoubleClick(object sender, MouseDoubleClickEventArgs e)
        {
            if (e.Button == MouseButtonType.Left && IsMinimized)
            {
                IsMinimized = false;
            }
        }

        private void _hitBox_MouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtonType.Left && !IsMinimized)
            {
                IsMinimized = true;
            }
        }

        private void LoadSkills()
        {
            if (World.Player != null)
            {
                foreach (SkillsGroup g in World.SkillsGroupManager.Groups)
                {
                    if (g.Count == 0)
                    {
                        continue;
                    }
                    SkillsGroupControl control = new SkillsGroupControl(this, g, 3, 3);
                    _skillsControl.Add(control);
                    _container.Add(control);

                    control.IsMinimized = false;

                    int count = g.Count;

                    for (int i = 0; i < count; i++)
                    {
                        byte index = g.GetSkill(i);

                        if (TradeSkills.Includes(index) && index < Client.Game.UO.FileManager.Skills.SkillsCount)
                        {
                            control.AddSkill(index, 0, 17 + i * 17);
                        }
                    }
                }
            }
        }

        public override void Update()
        {
            WantUpdateSize = true;

            bool wantUpdate = _container.WantUpdateSize;

            _bottomLine.Y = Height - 98;
            _bottomComment.Y = Height - 85;
            _area.Height = _container.Height = Height - (150 + _diffY);
            _skillsLabelSum.Y = _bottomComment.Y + 2;
            _checkReal.Y = Height - 58;
            _checkCaps.Y = Height - 45;


            base.Update();

            if (wantUpdate)
            {
                _container.ReArrangeChildren();
            }
        }


        public void Update(int skillIndex)
        {
            foreach (SkillsGroupControl c in _skillsControl)
            {
                if (c.UpdateSkillValue(skillIndex, _checkReal.IsChecked, _checkCaps.IsChecked))
                {
                    break;
                }
            }

            SumTotalSkills();
        }

        private void UpdateSkillsValues(object sender, EventArgs e)
        {
            Checkbox checkbox = (Checkbox) sender;

            if (_checkReal.IsChecked && _checkCaps.IsChecked)
            {
                if (checkbox == _checkReal)
                {
                    _checkCaps.IsChecked = false;
                }
                else
                {
                    _checkReal.IsChecked = false;
                }
            }

            foreach (SkillsGroupControl c in _skillsControl)
            {
                c.UpdateAllSkillsValues(_checkReal.IsChecked, _checkCaps.IsChecked);
            }

            SumTotalSkills();
        }

        public override void Save(XmlTextWriter writer)
        {
            base.Save(writer);
            writer.WriteAttributeString("isminimized", IsMinimized.ToString());
            writer.WriteAttributeString("height", _scrollArea.SpecialHeight.ToString());
        }

        public override void Restore(XmlElement xml)
        {
            base.Restore(xml);
            _scrollArea.Height = _scrollArea.SpecialHeight = Math.Max(430, int.Parse(xml.GetAttribute("height")));
        }

        private void SumTotalSkills()
        {
            _skillsLabelSum.Text = World.Player.Skills.Where(s => TradeSkills.Includes(s.Index)).Sum(s => _checkReal.IsChecked ? s.Base : s.Value).ToString("F1");
        }


        private class SkillsGroupControl : Control
        {
            private readonly StandardSkillsGump _gump;
            private readonly DataBox _box;
            private readonly Button _button;
            private bool _isMinimized;

            private readonly List<SkillItemControl> _skills = new List<SkillItemControl>();

            public SkillsGroupControl(StandardSkillsGump gump, SkillsGroup group, int x, int y)
            {
                _gump = gump;
                CanMove = false;
                AcceptMouseInput = true;
                WantUpdateSize = true;
                AcceptKeyboardInput = false;

                X = x;
                Y = y;
                Width = 200;
                Height = 20;

                _button = new Button(1000, 0x0827, 0x0827, 0x0827)
                {
                    ButtonAction = ButtonAction.Activate,
                    ContainsByBounds = true,
                    IsVisible = false
                };

                Add(_button);

                int width = Client.Game.UO.FileManager.Fonts.GetWidthASCII(6, group.Name);

                Add(new Label(group.Name, false, 0, font: 6)
                {
                    X = 16,
                    Y = -3,
                    AcceptMouseInput = false
                });

                int xx = width + 11 + 16;

                var groupLine = new GumpPicTiled(0x0835)
                {
                    X = xx,
                    Y = 5,
                    Width = 215 - xx,
                    AcceptMouseInput = false
                };

                Add(groupLine);

                Add(_box = new DataBox(0, 0, 0, 0));
            }


            public int Count => _skills.Count;

            public bool IsMinimized
            {
                get => _isMinimized;
                set
                {
                    ushort graphic = (ushort) (value ? 0x0827 : 0x826);

                    _button.ButtonGraphicNormal = graphic;
                    _button.ButtonGraphicOver = graphic;
                    _button.ButtonGraphicPressed = graphic;

                    _box.IsVisible = !value;
                    _box.WantUpdateSize = true;

                    Parent.WantUpdateSize = true;

                    _isMinimized = value;
                    WantUpdateSize = true;
                }
            }


            public void AddSkill(int index, int x, int y)
            {
                if (!TradeSkills.Includes(index))
                {
                    return;
                }
                SkillItemControl c = new SkillItemControl(_gump, index, x, y);
                _skills.Add(c);
                _box.Add(c);
                _box.WantUpdateSize = true;
                WantUpdateSize = true;

                if (!_button.IsVisible)
                {
                    _button.IsVisible = true;
                }
            }

            public void UpdateAllSkillsValues(bool showReal, bool showCaps)
            {
                foreach (SkillItemControl skill in _skills)
                {
                    skill.UpdateValueText(showReal, showCaps);
                }
            }

            public bool UpdateSkillValue(int index, bool showReal, bool showCaps)
            {
                foreach (SkillItemControl c in _skills)
                {
                    if (c.Index == index && index >= 0 && index < _gump.World.Player.Skills.Length)
                    {
                        Skill skill = _gump.World.Player.Skills[index];

                        if (skill == null)
                        {
                            return true;
                        }

                        c.UpdateValueText(showReal, showCaps);
                        c.SetStatus(skill.Lock);

                        return true;
                    }
                }

                return false;
            }


            public override void OnButtonClick(int buttonID)
            {
                if (buttonID == 1000)
                {
                    IsMinimized = !IsMinimized;
                }
            }

        }

        private class SkillItemControl : Control
        {
            private readonly StandardSkillsGump _gump;
            private readonly Button _buttonStatus;
            private Lock _status;
            private readonly Label _value;


            public SkillItemControl(StandardSkillsGump gump, int index, int x, int y)
            {
                _gump = gump;
                Index = index;
                X = x;
                Y = y;

                if (index < 0 || index >= Client.Game.UO.FileManager.Skills.Skills.Count)
                {
                    Dispose();

                    return;
                }

                Skill skill = gump.World.Player.Skills[Index];

                if (skill != null)
                {
                    if (skill.IsClickable)
                    {
                        Button buttonUse = new Button(0, 0x0837, 0x0838, 0x0838)
                        {
                            ButtonAction = ButtonAction.Activate,
                            X = 8
                        };

                        Add(buttonUse);
                    }

                    _status = skill.Lock;

                    ushort graphic = GetStatusButtonGraphic();

                    _buttonStatus = new Button(1, graphic, graphic, graphic)
                    {
                        ButtonAction = ButtonAction.Activate,
                        X = 251,
                        ContainsByBounds = true
                    };

                    Add(_buttonStatus);

                    Label name;
                    Add(name = new Label(skill.Name, false, 0x0288, font: 9));
                    name.X = 22;

                    Add(_value = new Label("", false, 0x0288, font: 9));

                    UpdateValueText(false, false);
                }
                else
                {
                    Dispose();

                    return;
                }


                Width = 255;
                Height = 17;
                WantUpdateSize = true;
                AcceptMouseInput = true;
                CanMove = false;
            }

            public readonly int Index;


            public override void OnButtonClick(int buttonID)
            {
                if (buttonID == 0) // use
                {
                    GameActions.UseSkill(Index);
                }
                else if (buttonID == 1) // change status
                {
                    if (_gump.World.Player == null)
                    {
                        return;
                    }

                    Skill skill = _gump.World.Player.Skills[Index];
                    byte newStatus = (byte) skill.Lock;

                    if (newStatus < 2)
                    {
                        newStatus++;
                    }
                    else
                    {
                        newStatus = 0;
                    }

                    NetClient.Socket.Send_SkillStatusChangeRequest((ushort)Index, newStatus);

                    skill.Lock = (Lock) newStatus;
                    SetStatus((Lock) newStatus);
                }
            }

            public void SetStatus(Lock status)
            {
                _status = status;
                ushort graphic = GetStatusButtonGraphic();

                _buttonStatus.ButtonGraphicNormal = graphic;
                _buttonStatus.ButtonGraphicOver = graphic;
                _buttonStatus.ButtonGraphicPressed = graphic;
            }

            public void UpdateValueText(bool showReal, bool showCap)
            {
                if (_gump.World.Player == null || Index < 0 || Index >= _gump.World.Player.Skills.Length)
                {
                    return;
                }

                Skill skill = _gump.World.Player.Skills[Index];

                if (skill != null)
                {
                    double val = skill.Value;

                    if (showReal)
                    {
                        val = skill.Base;
                    }
                    else if (showCap)
                    {
                        val = skill.Cap;
                    }

                    _value.Text = $"{val:F1}";
                    _value.X = 250 - _value.Width;
                }
            }

            private ushort GetStatusButtonGraphic()
            {
                switch (_status)
                {
                    default:
                    case Lock.Up: return 0x0984;

                    case Lock.Down: return 0x0986;

                    case Lock.Locked: return 0x082C;
                }
            }

        }
    }
}
