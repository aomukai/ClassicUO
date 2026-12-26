// SPDX-License-Identifier: BSD-2-Clause
using System;
using System.Collections.Generic;
using ClassicUO.Configuration;
using ClassicUO.Game.Data;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.Game.Scenes;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.Input;
using ClassicUO.IO;
using ClassicUO.Network;
using ClassicUO.Utility.Logging;
using Sanctuary;

namespace ClassicUO.Game;

internal static partial class ClassCombatClient
{
    private static readonly HashSet<uint> _hostiles = new();
    private static readonly HashSet<uint> _allies = new();
    private static bool _queried, _pursuing, _wasDead;
    private static Entity _selectionFallback;
    private static uint _sequence, _target, _lastPath, _recoveryUntil;
    public static bool Recovering => Enabled && unchecked((int)(_recoveryUntil - Time.Ticks)) > 0;
    private static int _pathX, _pathY, _pathZ, _pathRange;
    private const int PursuitUpdateMs = 200;
    private static readonly bool TracePursuit = Environment.GetEnvironmentVariable("SANCTUARY_TRACE_MOVEMENT") == "1";
    private static bool _rightHeld;
    private static uint _heldUnit, _nextHoldUpdate;
    private static CombatAbility _heldAbility;
    private static bool _groundHeld, _groundGesture;
    private static bool _groundWasHold, _groundCancelled;
    private static bool _groundStartsOnDoor;
    private static uint _groundDownAt;
    private const int GroundHoldThresholdMs = 200;
    private static bool _attackHeld, _attackGesture;
    private static uint _nextAttackUpdate;
    private static CombatAbility _attackAbility;
    public static bool AttackGesture => _attackGesture;
    private static uint _nextGroundUpdate;
    private static int _groundX, _groundY, _groundZ;
    private readonly record struct DoorRoute(Item Door, int X, int Y, int Z, Direction Direction,
        Microsoft.Xna.Framework.Point Aim, bool DoubleClick = false);
    private static DoorRoute? _doorRoute;
    private static Item _approachItem;
    private static int _approachMap, _approachDistance;
    private static DoorRoute? _pendingDoorClick;
    private static uint _doorClickAt;
    public static bool GroundGesture => _groundGesture;
    private readonly record struct AnimationLease(byte Action, int Cycle, uint Until);
    private static readonly Dictionary<uint, AnimationLease> _animations = new();
    private static readonly List<uint> _expiredAnimations = new();
    private static uint _nextAnimationCleanup;
    public static void ReceiveAnimation(World world, ref StackDataReader reader)
    {
        if (!world.InGame || reader.Remaining != 8 || reader.ReadUInt8() != CombatProtocol.Version)
        {
            return;
        }
        uint serial = reader.ReadUInt32BE();
        byte action = reader.ReadUInt8();
        int cycle = reader.ReadUInt16BE();
        if (cycle > 0 && world.Mobiles.Get(serial) != null)
        {
            _animations[serial] = new AnimationLease(action, cycle, Time.Ticks + (uint)cycle);
        }
    }
    private static void ExpireAnimations()
    {
        if (unchecked((int)(Time.Ticks - _nextAnimationCleanup)) < 0)
        {
            return;
        }
        _nextAnimationCleanup = Time.Ticks + 200;
        _expiredAnimations.Clear();
        foreach (var (serial, lease) in _animations)
        {
            if (unchecked((int)(Time.Ticks - lease.Until)) >= 0)
            {
                _expiredAnimations.Add(serial);
            }
        }
        foreach (uint serial in _expiredAnimations)
        {
            _animations.Remove(serial);
        }
    }
    private static int _leftRange = 1;
    private static byte _animation;
    private static int _animationCycle;
    private static uint _animationUntil;
    public static int AnimationDelay(uint serial, int action, int frames, int fallback)
    {
        if (_animations.TryGetValue(serial, out var lease) && lease.Action == action
            && frames > 0 && unchecked((int)(lease.Until - Time.Ticks)) > 0)
        {
            return Math.Max(10, lease.Cycle / frames);
        }
        return Enabled && serial == Client.Game.UO.World.Player?.Serial && action == _animation
            && frames > 0 && unchecked((int)(_animationUntil - Time.Ticks)) > 0
            ? Math.Max(10, _animationCycle / frames) : fallback;
    }
    public static bool Enabled { get; private set; }
    public static bool Running => ProfileManager.CurrentProfile.DiabloRun;
    public static void ToggleMovement()
    {
        if (Enabled)
        {
            ProfileManager.CurrentProfile.DiabloRun = !Running;
            Send(CombatRequest.MovementMode, serial: Running ? 1u : 0u);
        }
    }
    public static CombatAbility Left { get; private set; }
    public static CombatAbility Right { get; private set; }
    public static int TeethRank { get; private set; }

    public static void Reset()
    {
        _channelSource=-1;_channelAbility=CombatAbility.None;
        ClassStatsClient.Reset();
        ClassLootClient.Reset();
        ClassBeltClient.Reset();
        ClassSkillBindingsClient.Reset();
        CharacterTitlesClient.Reset();
        _animations.Clear();
        _nextAnimationCleanup = Time.Ticks;
        Enabled = _queried = _pursuing = _rightHeld = _wasDead = false;
        _heldUnit = 0;
        _groundHeld = _groundGesture = false;
        _approachItem = null;
        _doorRoute = null;
        _pendingDoorClick = null;
        _groundWasHold = _groundCancelled = false;
        _attackHeld = _attackGesture = false;
        _sequence = _target = 0;
        _lastPath = Time.Ticks - PursuitUpdateMs;
        _hostiles.Clear(); _allies.Clear(); MovementOnly = false;
        _selectionFallback = null;
        _leftRange = 1;
        _animationUntil = _recoveryUntil = Time.Ticks;
    }
    public static bool MovementOnly { get; private set; }
    public static bool Ally(Mobile target) => Enabled && target != null && !target.IsDead && !target.IsDestroyed
        && (_allies.Contains(target.Serial) || AvatarDialogueClient.IsOwnCompanion(target.World, target));
    public static bool Occupied(World world, int x, int y, int z)
    {
        if (world.Player.IsDead) { return false; }
        if (x == world.Player.X && y == world.Player.Y && Math.Abs(z - world.Player.Z) < 16 && !MovementOnly) { return false; }
        var tile = world.Map.GetTile(x, y, false);
        if (tile == null) { return false; }
        while (tile.TPrevious != null) { tile = tile.TPrevious; }
        for (var obj = tile; obj != null; obj = obj.TNext)
        {
            if (obj is Mobile mob && mob != world.Player && !mob.IsWardProtectedLazarus && !RavenAppearance.IsFlock(mob.Graphic)
                && !mob.IsDead && mob.Z + 16 > z && z + 16 > mob.Z
                && !AvatarDialogueClient.IsOwnCompanion(world, mob))
                return true;
        }
        return false;
    }
    public static bool Hostile(Mobile target) => target != null && !target.IsDead && !target.IsDestroyed && _hostiles.Contains(target.Serial);

    private static bool SpellTarget(CombatAbility ability, Mobile target) =>
        Hostile(target) || (ability == CombatAbility.Raven || ClassAbilities.NecromancerCurse(ability))
        && target is { IsDead: false, IsDestroyed: false, NameStyle: MobileNameStyle.Neutral or MobileNameStyle.Hostile };

    private static bool HasCurseBinding()
    {
        if (ClassAbilities.NecromancerCurse(Left) || ClassAbilities.NecromancerCurse(Right))
            return true;
        for (int slot = 0; slot < SkillBindingProtocol.Slots; slot++)
            if (ClassAbilities.NecromancerCurse(ClassSkillBindingsClient.Quick(slot)))
                return true;
        return false;
    }

    public static void BeginSelection() => _selectionFallback = null;

    public static void ConsiderSelectionFallback(Mobile mobile, Microsoft.Xna.Framework.Rectangle bounds)
    {
        if (!Enabled || !(Hostile(mobile) || SpellTarget(CombatAbility.AmplifyDamage, mobile) && HasCurseBinding())
            || mobile.World.TargetManager.IsTargeting
            || mobile.World.CustomHouseManager != null || Client.Game.UO.GameCursor.ItemHold.Enabled
            || bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }
        ConsiderBodyFallback(mobile, bounds);
    }
    public static void ConsiderCorpseFallback(Item corpse, Microsoft.Xna.Framework.Rectangle bounds)
    {
        if (Enabled && corpse.IsCorpse && corpse.World.TargetManager.IsTargeting
            && corpse.World.CustomHouseManager == null && !Client.Game.UO.GameCursor.ItemHold.Enabled)
        {
            ConsiderBodyFallback(corpse, bounds);
        }
    }
    private static void ConsiderBodyFallback(Entity mobile, Microsoft.Xna.Framework.Rectangle bounds)
    {
        bounds.Inflate(3, 3);
        if (!bounds.Contains(SelectedObject.TranslatedMousePositionByViewport))
        {
            return;
        }
        var previous = _selectionFallback;
        var depth = mobile.CalculateDepthZ();
        if (previous == null || depth > previous.CalculateDepthZ()
            || depth == previous.CalculateDepthZ() && mobile.Serial < previous.Serial)
        {
            _selectionFallback = mobile;
        }
    }

    public static void FinishSelection()
    {
        var fallback = _selectionFallback;
        _selectionFallback = null;
        // The normal pixel pass wins for every creature and usable item. Filled
        // bodies only replace ground/background pixels, with normal wall occlusion.
        if (!UIManager.IsMouseOverWorld || fallback == null || SelectedObject.Object is Mobile or Item)
        {
            return;
        }
        if (SelectedObject.Object is not GameObject picked || fallback.CalculateDepthZ() >= picked.CalculateDepthZ())
        {
            SelectedObject.Object = fallback;
        }
    }

    public static void Update(World world)
    {
        ExpireAnimations();
        if (!_queried)
        {
            _queried = true;
            Send(CombatRequest.Hello);
            Send(CombatRequest.MovementMode, serial: Running ? 1u : 0u);
        }
        if (!Enabled)
        {
            return;
        }
        if (_wasDead != world.Player.IsDead)
        {
            _wasDead = world.Player.IsDead;
            _recoveryUntil = Time.Ticks;
            Stop(world);
            _animations.Remove(world.Player.Serial);
        }
        ClassStatsClient.Update();
        ClassLootClient.Update();
        ClassBeltClient.Update();
        ClassSkillBindingsClient.Update(world);
        if (UIManager.GetGump<ProgressionButtonsGump>() == null)
        {
            UIManager.Add(new ProgressionButtonsGump(world));
        }
        UpdateChannel(world);
        UpdateAttackHold(world);
        UpdateRightHold(world);
        if (Recovering)
        {
            return;
        }
        UpdateGroundHold(world);
        UpdateDoorRoute(world);
        UpdateApproach(world);
        if (Keyboard.Shift)
        {
            world.Player.Pathfinder.StopAutoWalk();
            return;
        }
        if (_target == 0)
        {
            return;
        }
        var enemy = world.Mobiles.Get(_target);
        if (!Hostile(enemy) || world.Player.IsDead || enemy.Distance > CombatProtocol.SightRange)
        {
            Stop(world);
            return;
        }
        // Remote steps contain the latest server position; X/Y may still be
        // interpolating toward it. Plan from our own committed endpoint as well.
        enemy.GetEndPosition(out int targetX, out int targetY, out sbyte targetZ, out _);
        world.Player.GetEndPosition(out int playerX, out int playerY, out sbyte playerZ, out _);
        int range = _leftRange;
        if (Math.Max(Math.Abs(targetX - playerX), Math.Abs(targetY - playerY)) <= range
            && Math.Abs(targetZ - playerZ) < 16)
        {
            if (_pursuing)
            {
                world.Player.Pathfinder.StopAutoWalk();
                _pursuing = false;
            }
            return;
        }
        if (unchecked((int)(Time.Ticks - _lastPath)) >= PursuitUpdateMs
            && world.Player.Walker.LastStepRequestTime <= Time.Ticks
            && (!world.Player.Pathfinder.AutoWalking || targetX != _pathX || targetY != _pathY
                || targetZ != _pathZ || range != _pathRange))
        {
            _lastPath = Time.Ticks;
            _pathX = targetX;
            _pathY = targetY;
            _pathZ = targetZ;
            _pathRange = range;
            if (TracePursuit)
            {
                Log.Trace($"Pursuit path: tick={Time.Ticks} target={enemy.Serial:X8} at={targetX},{targetY},{targetZ} range={range}");
            }
            _pursuing = world.Player.Pathfinder.WalkTo(targetX, targetY, targetZ, range, responsive: true);
        }
    }
    public static void Receive(World world, ref StackDataReader reader)
    {
        if (!world.InGame || reader.Remaining < 28 || reader.ReadUInt8() != CombatProtocol.Version)
        {
            return;
        }
        var ack = reader.ReadUInt32BE();
        Left = (CombatAbility)reader.ReadUInt8();
        Right = (CombatAbility)reader.ReadUInt8();
        TeethRank = reader.ReadUInt8();
        var target = reader.ReadUInt32BE();
        var count = reader.ReadUInt8();
        var running = reader.ReadUInt8() != 0;
        _leftRange = Math.Clamp((int)reader.ReadUInt8(), 1, CombatProtocol.SightRange);
        reader.ReadUInt16BE(); // Left cycle, reserved for the binding UI.
        reader.ReadUInt16BE(); // Right cycle.
        _animation = reader.ReadUInt8();
        _animationCycle = reader.ReadUInt16BE();
        _animationUntil = Time.Ticks + reader.ReadUInt16BE();
        _recoveryUntil = Time.Ticks + reader.ReadUInt16BE();
        MovementOnly = reader.ReadUInt8() != 0;
        if (count > CombatProtocol.MaxHostiles || reader.Remaining < count * 4 + 1)
        {
            return;
        }
        bool firstSnapshot = !Enabled;
        Enabled = true;
        _hostiles.Clear();
        for (var i = 0; i < count; i++)
        {
            _hostiles.Add(reader.ReadUInt32BE());
        }
        int allyCount = reader.ReadUInt8();
        if (allyCount > CombatProtocol.MaxAllies || reader.Remaining != allyCount * 4) { return; }
        _allies.Clear();
        for (int i = 0; i < allyCount; i++) { _allies.Add(reader.ReadUInt32BE()); }
        if (firstSnapshot)
        {
            UIManager.GetGump<TopBarGump>()?.Dispose();
            UIManager.GetGump<MiniMapGump>()?.Dispose();
            SanctuarySkillsGump.ReplaceLegacy(world);
        }
        if (unchecked((int)(ack - _sequence)) >= 0)
        {
            ProfileManager.CurrentProfile.DiabloRun = running;
            if (_target != target && _pursuing)
            {
                world.Player.Pathfinder.StopAutoWalk();
                _pursuing = false;
            }
            _target = target;
        }
    }
    public static void Select(World world, Mobile target)
    {
        _rightHeld = _groundHeld = _attackHeld = false;
        StopMovement(world);
        _target = 0;
        _lastPath = Time.Ticks - PursuitUpdateMs;
        if ((Left == CombatAbility.Raven || ClassAbilities.NecromancerCurse(Left)) && SpellTarget(Left, target))
        {
            Send(CombatRequest.Cast, target.Serial, Left, target.X, target.Y, target.Z);
        }
        else if (Hostile(target))
        {
            world.TargetManager.LastAttack = target.Serial;
            Send(CombatRequest.Attack, target.Serial);
        }
        else if (ClassAbilities.AllyTarget(Left) && target != world.Player && Ally(target))
        {
            Send(CombatRequest.Cast, target.Serial, Left, target.X, target.Y, target.Z);
        }
    }
    private static void StopMovement(World world)
    {
        _approachItem = null;
        _doorRoute = null;
        _pendingDoorClick = null;
        world.Player.Pathfinder.StopAutoWalk();
        _pursuing = false;
    }
    public static void Stop(World world, bool cancelPending = true)
    {
        EndChannel();
        if (_groundGesture)
        {
            _groundCancelled = true;
        }
        _rightHeld = _groundHeld = _attackHeld = false;
        StopMovement(world);
        _target = 0;
        world.TargetManager.LastAttack = 0;
        if (cancelPending)
            Send(CombatRequest.Stop);
    }
    public static bool QuickCast(World world, int slot, CombatAbility ability)
    {
        if (!Enabled || world.Player.IsDead || MovementOnly || Recovering || (!UIManager.IsMouseOverWorld && !SkillBindingProtocol.IsUtility(ability))
            || UIManager.IsDragging || world.TargetManager.IsTargeting || world.CustomHouseManager != null
            || Client.Game.UO.GameCursor.ItemHold.Enabled
            || ClassAbilities.ItemTarget(ability) && SelectedObject.Object is not Item { IsCorpse: false }) { return false; }
        if (SkillBindingProtocol.IsUtility(ability))
        {
            ClassSkillBindingsClient.Use(slot, ability, 0, world.Player.X, world.Player.Y, world.Player.Z);
            return true;
        }
        if(IsChannel(ability)){return BeginChannel(world,slot+2);}
        if (ClassAbilities.SkeletonSummon(ability))
        {
            Stop(world, cancelPending: false);
            ClassSkillBindingsClient.Use(slot, ability, 0, world.Player.X, world.Player.Y, world.Player.Z);
            return true;
        }
        if (ClassAbilities.NecromancerCurse(ability) && SelectedObject.Object is Mobile mobile && !SpellTarget(ability, mobile))
            return true;
        if (!ClassBeltClient.TryAim(world, out var x, out var y, out var z)) { return false; }
        uint target = ClassAbilities.DemonSummon(ability)
            || ability is CombatAbility.CorpseExplosion or CombatAbility.PoisonExplosion or CombatAbility.FindItem or CombatAbility.Revive or CombatAbility.FindPotion or CombatAbility.GrimWard or CombatAbility.Engorge
            || ability == CombatAbility.BonePrison && SelectedObject.Object is not Mobile
            || ability == CombatAbility.Raven && (SelectedObject.Object is not Mobile ravenTarget || !SpellTarget(ability, ravenTarget))
            ? 0 : SelectedObject.Object is Entity entity ? entity.Serial : 0;
        Stop(world);
        ClassSkillBindingsClient.Use(slot, ability, target, x, y, z);
        return true;
    }
    public static bool TrySkillMacro(World world, string text)
    {
        if (!Enabled)
        {
            return false;
        }
        CombatAbility ability = text.Trim().ToLowerInvariant() switch
        {
            "[cast raiseskeleton" => CombatAbility.RaiseSkeleton,
            "[cast teleport" => CombatAbility.Teleport,
            "[cast teeth" => CombatAbility.Teeth,
            "[cast basicattack" => CombatAbility.BasicAttack,
            _ => CombatAbility.None
        };
        if (ability == CombatAbility.None)
        {
            return false;
        }
        Stop(world, cancelPending: !ClassAbilities.SkeletonSummon(ability));
        if (ability == CombatAbility.RaiseSkeleton)
        {
            Send(CombatRequest.Cast, ability: ability);
        }
        else if (ability == CombatAbility.Teleport)
        {
            SendPointAim(world, CombatRequest.Cast, ability);
        }
        else if (SelectedObject.Object is Mobile target)
        {
            if (SpellTarget(ability, target) || ClassAbilities.AllyTarget(ability) && target != world.Player && Ally(target))
            {
                Send(CombatRequest.Cast, target.Serial, ability, target.X, target.Y, target.Z);
            }
        }
        else
        {
            SendPointAim(world, CombatRequest.Cast, ability);
        }
        return true;
    }
    public static bool LeftClick(World world)
    {
        if (!Enabled || UIManager.IsDragging || Client.Game.UO.GameCursor.ItemHold.Enabled
            || world.TargetManager.IsTargeting || world.CustomHouseManager != null)
        {
            return false;
        }
        var obj = SelectedObject.Object;
        if (Left == CombatAbility.Teleport && UIManager.IsMouseOverWorld)
        { Stop(world); SendPointAim(world, CombatRequest.Cast, CombatAbility.Teleport); return true; }
        if (ClassAbilities.SkeletonSummon(Left) && !world.Player.IsDead && obj is Mobile enemy && Hostile(enemy))
        {
            Stop(world, cancelPending: false);
            Send(CombatRequest.HoldAttack, ability: Left);
            return true;
        }
        // Monster corpses are click-through; loot arrives via the nearby grid.
        // Only your own corpse keeps its recovery trigger outside targeting.
        if (obj is Item { IsCorpse: true } corpse && corpse.Serial == ClassLootClient.OwnCorpse)
        {
            Stop(world);
            ClassLootClient.OpenCorpse(corpse.Serial);
            return true;
        }
        if (obj is Mobile mobile)
        {
            if (SpellTarget(Left, mobile) || ClassAbilities.AllyTarget(Left) && mobile != world.Player && Ally(mobile))
            {
                Select(world, mobile);
                return true;
            }
            Stop(world);
            // Keep ordinary single/double click and context-menu interaction for friendlies.
            return false;
        }
        if (!world.Player.IsDead && !Keyboard.Shift && GetDoorRoute(world, obj) is { } route)
        {
            Stop(world);
            if (ReferenceEquals(obj, route.Door))
            {
                // Give the second click a chance to claim the door before the first can move it.
                _pendingDoorClick = route;
                _doorClickAt = Time.Ticks + Mouse.MOUSE_DELAY_DOUBLE_CLICK;
                return true;
            }
            return StartDoorRoute(world, route);
        }
        if (IsGround(obj))
        {
            Stop(world);
            if (!Keyboard.Shift && obj is GameObject point)
            {
                WalkToCursor(world, point.X, point.Y, point.Z);
            }
            return true;
        }
        return false;
    }
    public static bool BeginAttackHold(World world)
    {
        if (!Enabled || (!Keyboard.Shift&&!IsChannel(Left)) || !UIManager.IsMouseOverWorld || UIManager.IsDragging
            || world.Player.IsDead || world.TargetManager.IsTargeting
            || Client.Game.UO.GameCursor.ItemHold.Enabled || world.CustomHouseManager != null)
        {
            return false;
        }
        if(IsChannel(Left))
        {if(BeginChannel(world,0)){_attackGesture=true;return true;}return false;}
        Stop(world, cancelPending: !ClassAbilities.SkeletonSummon(Left));
        _attackHeld = _attackGesture = true;
        _attackAbility = Left;
        _nextAttackUpdate = Time.Ticks;
        UpdateAttackHold(world);
        return true;
    }
    public static bool FinishAttackHold()
    {
        EndChannel(0);
        bool gesture = _attackGesture;
        _attackGesture = false;
        EndAttackHold();
        return gesture;
    }
    private static void EndAttackHold()
    {
        if (_attackHeld)
        {
            _attackHeld = false;
            Send(CombatRequest.ReleaseAttack);
        }
    }
    private static void UpdateAttackHold(World world)
    {
        if (!_attackHeld)
        {
            return;
        }
        if (!Mouse.LButtonPressed || !Keyboard.Shift || !Client.Game.IsActive || !UIManager.IsMouseOverWorld
            || world.Player.IsDead || world.TargetManager.IsTargeting || Client.Game.UO.GameCursor.ItemHold.Enabled
            || world.CustomHouseManager != null || UIManager.IsDragging || Left != _attackAbility)
        {
            // Keep consuming this gesture until mouse-up, even if Shift is released
            // first. It must never fall through into a chase or a ground path.
            EndAttackHold();
            return;
        }
        StopMovement(world);
        if (unchecked((int)(Time.Ticks - _nextAttackUpdate)) >= 0)
        {
            _nextAttackUpdate = Time.Ticks + CombatProtocol.HoldHeartbeatMs;
            if (ClassAbilities.SkeletonSummon(_attackAbility))
            {
                Send(CombatRequest.HoldAttack, ability: _attackAbility);
            }
            else if (SelectedObject.Object is Mobile enemy && (SpellTarget(_attackAbility, enemy) || ClassAbilities.AllyTarget(_attackAbility) && enemy != world.Player && Ally(enemy)))
            {
                Send(CombatRequest.HoldAttack, enemy.Serial, _attackAbility, enemy.X, enemy.Y, enemy.Z);
            }
            else
            {
                SendPointAim(world, CombatRequest.HoldAttack, _attackAbility);
            }
        }
    }
    private static bool IsGround(object obj) => obj is Land or Static or Multi
        || obj is Item { IsLocked: true, ItemData.IsSurface: true, ItemData.IsImpassable: false, ItemData.Height: 0 } item
            && !IsSolenHole(item);

    // Underground Solen passages use a tinted marble-floor tile as their clickable component.
    private static bool IsSolenHole(Item item) => item is
    {
        Graphic: 0x0495, Hue: 1, X: >= 5654 and <= 5920, Y: >= 1791 and <= 2022
    } && item.World.MapIndex is 0 or 1;

    public static bool BeginGroundHold(World world, bool allowDoor = false)
    {
        if (!Enabled || !UIManager.IsMouseOverWorld || world.TargetManager.IsTargeting
            || Client.Game.UO.GameCursor.ItemHold.Enabled || world.CustomHouseManager != null)
        {
            return false;
        }
        var selected = SelectedObject.Object;
        bool startsOnDoor = allowDoor && !world.Player.IsDead && DoorThreshold(selected, out _, out _, out _) >= 0;
        if (!startsOnDoor && !IsGround(selected))
            return false;

        Stop(world);
        _groundHeld = _groundGesture = true;
        _groundStartsOnDoor = startsOnDoor;
        _groundWasHold = _groundCancelled = false;
        _groundDownAt = Time.Ticks;
        _groundX = _groundY = -1;
        _nextGroundUpdate = Time.Ticks;
        UpdateGroundHold(world);
        return true;
    }
    public static bool FinishGroundHold(World world)
    {
        bool gesture = _groundGesture;
        bool held = _groundWasHold || unchecked((int)(Time.Ticks - _groundDownAt)) >= GroundHoldThresholdMs;
        _groundHeld = _groundGesture = false;
        if (gesture && (held || _groundCancelled || Keyboard.Shift))
        {
            StopMovement(world);
        }
        return gesture && (!_groundStartsOnDoor || held || _groundCancelled);
    }
    private static void UpdateGroundHold(World world)
    {
        if (!_groundHeld)
        {
            return;
        }
        _groundWasHold |= unchecked((int)(Time.Ticks - _groundDownAt)) >= GroundHoldThresholdMs;
        if (_groundStartsOnDoor && !_groundWasHold)
            return;

        if (!Mouse.LButtonPressed)
        {
            _groundHeld = false;
            return;
        }
        if (!Client.Game.IsActive || !UIManager.IsMouseOverWorld
            || world.TargetManager.IsTargeting || Client.Game.UO.GameCursor.ItemHold.Enabled)
        {
            _groundHeld = false;
            StopMovement(world);
            _groundCancelled = true;
            return;
        }
        if (Keyboard.Shift)
        {
            StopMovement(world);
            return;
        }
        if (unchecked((int)(Time.Ticks - _nextGroundUpdate)) < 0)
        {
            return;
        }
        _nextGroundUpdate = Time.Ticks + CombatProtocol.HoldHeartbeatMs;
        if (_doorRoute is { } previous)
        {
            if (Math.Abs(Mouse.Position.X - previous.Aim.X) <= 5 && Math.Abs(Mouse.Position.Y - previous.Aim.Y) <= 5)
                return;
            StopMovement(world);
        }
        var selected = SelectedObject.Object;
        if (!world.Player.IsDead && GetDoorRoute(world, selected) is { } route && StartDoorRoute(world, route))
            return;
        if (!IsGround(selected) || selected is not GameObject point)
            return;

        int x = point.X, y = point.Y, z = point.Z;
        if (_groundX != x || _groundY != y || _groundZ != z || !world.Player.Pathfinder.AutoWalking)
        {
            _groundX = x;
            _groundY = y;
            _groundZ = z;
            if (world.Player.X != x || world.Player.Y != y || Math.Abs(world.Player.Z - z) >= 16)
            {
                WalkToCursor(world, x, y, z);
            }
        }
    }

    private static void WalkToCursor(World world, int x, int y, int z)
    {
        var player = world.Player;
        player.GetEndPosition(out int startX, out int startY, out sbyte startZ, out _);
        bool oneTile = Math.Max(Math.Abs(x - startX), Math.Abs(y - startY)) == 1 && Math.Abs(z - startZ) < 16;
        player.Pathfinder.WalkTo(x, y, z, 0, responsive: true, forceWalk: oneTile);
    }

    public static bool CanApproach(World world, Item item)
    {
        if (!Enabled || !item.OnGround || item.IsDestroyed || item.Distance > CombatProtocol.ApproachRange
            || DoorThreshold(item, out _, out _, out _) >= 0)
            return false;
        return world.OPL.TryGetNameAndData(item.Serial, out _, out string properties)
            && properties?.Contains(CombatProtocol.ApproachHint, StringComparison.OrdinalIgnoreCase) == true;
    }

    public static void Approach(World world, Item item)
    {
        Stop(world);
        _approachMap = world.MapIndex;
        _approachDistance = IsSolenHole(item) ? 4 : item.Graphic is 0x1775 or 0x1776 ? 3 : 1;
        bool routed = false;
        if (world.OPL.TryGetNameAndData(item.Serial, out _, out string properties) && properties != null)
            foreach (var side in CombatProtocol.WorkSides)
                if (properties.Contains($"{CombatProtocol.ApproachHint} ({side.Label})", StringComparison.OrdinalIgnoreCase))
                {
                    routed = world.Player.Pathfinder.WalkTo(item.X + side.X, item.Y + side.Y, item.Z, 0, responsive: true);
                    break;
                }
        if (routed || world.Player.Pathfinder.WalkTo(item.X, item.Y, item.Z, _approachDistance, responsive: true))
        {
            _approachItem = item;
            UpdateApproach(world);
        }
    }

    private static void UpdateApproach(World world)
    {
        if (_approachItem is not { } item) return;
        var player = world.Player;
        if (item.IsDestroyed || !item.OnGround || _approachMap != world.MapIndex || player.IsDead
            || world.TargetManager.IsTargeting || Keyboard.Shift || item.Distance > CombatProtocol.ApproachRange)
        {
            StopMovement(world);
            return;
        }
        if (player.Steps.Count != 0 || player.Walker.StepsCount != 0 || player.Pathfinder.AutoWalking) return;
        if (item.Distance <= _approachDistance && Math.Abs(player.Z - item.Z) < 16)
        {
            StopMovement(world);
            GameActions.DoubleClick(world, item.Serial);
        }
        else
            _approachItem = null;
    }

    private static int DoorThreshold(object selected, out int x, out int y, out int z)
    {
        x = y = z = 0;
        if (selected is not Item { IsDestroyed: false, ItemData.IsDoor: true } door)
            return -1;
        int facing = DoorwayArt.Facing(door.Graphic, out bool open);
        if (facing < 0)
            return -1;
        var offset = open ? DoorwayArt.OpenOffset(facing) : default;
        (x, y, z) = (door.X - offset.X, door.Y - offset.Y, door.Z);
        return facing;
    }

    private static DoorRoute? GetDoorRoute(World world, object selected)
    {
        int px = world.Player.X, py = world.Player.Y;
        int facing = DoorThreshold(selected, out int x, out int y, out int z);
        if (facing >= 0 && selected is Item aimed && Math.Max(Math.Abs(x - px), Math.Abs(y - py)) <= CombatProtocol.ApproachRange)
        {
            if (facing < 4)
                return new(aimed, x, y + (py <= y ? -1 : 1), z, py <= y ? Direction.South : Direction.North, Mouse.Position);
            if (facing >= 4)
                return new(aimed, x + (px <= x ? -1 : 1), y, z, px <= x ? Direction.East : Direction.West, Mouse.Position);
        }

        // Aiming straight through a nearby doorway also works when a wall hides its graphic.
        if (IsGround(selected) && selected is GameObject point
            && Math.Abs(world.Player.Z - point.Z) < 16)
        {
            int dx = point.X - px, dy = point.Y - py;
            int distance = Math.Abs(dx) + Math.Abs(dy);
            if ((dx == 0 || dy == 0) && distance is >= 1 and <= 3)
            {
                int sx = Math.Sign(dx), sy = Math.Sign(dy);
                var direction = sx == 0 ? sy > 0 ? Direction.South : Direction.North
                    : sx > 0 ? Direction.East : Direction.West;
                for (int step = 1; step <= distance; step++)
                {
                    x = px + step * sx;
                    y = py + step * sy;
                    if (FindDoor(world, x, y, dx == 0) is { } door)
                        return new(door, x - sx, y - sy, door.Z, direction, Mouse.Position);
                }
            }
        }
        return null;
    }

    private static Item FindDoor(World world, int x, int y, bool northSouth)
    {
        for (int tx = x - 1; tx <= x + 1; tx++)
        for (int ty = y - 1; ty <= y + 1; ty++)
        {
            var tile = world.Map.GetTile(tx, ty, false);
            while (tile?.TPrevious != null)
                tile = tile.TPrevious;
            for (var obj = tile; obj != null; obj = obj.TNext)
            {
                int facing = DoorThreshold(obj, out int doorX, out int doorY, out int doorZ);
                if (facing >= 0 && (facing < 4) == northSouth && doorX == x && doorY == y
                    && Math.Abs(doorZ - world.Player.Z) < 16)
                    return (Item)obj;
            }
        }
        return null;
    }

    private static bool StartDoorRoute(World world, DoorRoute route)
    {
        var player = world.Player;
        if ((player.X != route.X || player.Y != route.Y || Math.Abs(player.Z - route.Z) >= 16) && !player.Pathfinder.WalkTo(route.X, route.Y, route.Z, 0, responsive: true))
            return false;

        _doorRoute = route;
        return true;
    }

    public static bool DoubleClickDoor(World world, Item door)
    {
        if (!Enabled || world.Player.IsDead || world.TargetManager.IsTargeting || Keyboard.Shift
            || UIManager.IsDragging || Client.Game.UO.GameCursor.ItemHold.Enabled || world.CustomHouseManager != null)
            return false;

        Stop(world);
        if (GetDoorRoute(world, door) is not { } route || !StartDoorRoute(world, route with { DoubleClick = true }))
            Send(CombatRequest.CrossDoor, door.Serial, crossing: CombatProtocol.DoorDoubleClick);
        return true;
    }

    private static void UpdateDoorRoute(World world)
    {
        if (_pendingDoorClick is { } click && unchecked((int)(Time.Ticks - _doorClickAt)) > 0)
        {
            _pendingDoorClick = null;
            if (!click.Door.IsDestroyed && !world.Player.IsDead && !world.TargetManager.IsTargeting && !Keyboard.Shift)
                StartDoorRoute(world, click);
        }
        if (_doorRoute is not { } route)
            return;
        var player = world.Player;
        if (route.Door.IsDestroyed || player.IsDead || world.TargetManager.IsTargeting || Keyboard.Shift)
        {
            StopMovement(world);
            return;
        }
        if (player.Steps.Count != 0 || player.Walker.StepsCount != 0)
            return;
        if (player.X == route.X && player.Y == route.Y && Math.Abs(player.Z - route.Z) < 16)
        {
            _groundCancelled |= _groundGesture;
            _groundHeld = false;
            StopMovement(world);
            Send(CombatRequest.CrossDoor, route.Door.Serial,
                crossing: route.DoubleClick ? CombatProtocol.DoorDoubleClick : (byte)route.Direction);
        }
        else if (!player.Pathfinder.AutoWalking)
        {
            _doorRoute = null;
        }
    }
    public static bool RightClick(World world)
    {
        if (!Enabled)
        {
            return false;
        }
        if(IsChannel(Right)){BeginChannel(world,1);return true;}
        EndRightHold();
        EndAttackHold();
        if (world.TargetManager.IsTargeting)
        {
            world.TargetManager.CancelTarget();
            return true;
        }
        if (Client.Game.UO.GameCursor.ItemHold.Enabled || world.CustomHouseManager != null
            || Right == CombatAbility.None || Right == CombatAbility.Teeth && TeethRank == 0)
        {
            return true;
        }
        var obj = SelectedObject.Object;
        bool groundAim = ClassAbilities.DemonSummon(Right)
            || Right is CombatAbility.Teleport or CombatAbility.CorpseExplosion or CombatAbility.PoisonExplosion or CombatAbility.FindItem;
        if (obj is Mobile mobile && !SpellTarget(Right, mobile) && Right != CombatAbility.Raven
            && !groundAim && !ClassAbilities.SkeletonSummon(Right)
            && !ClassAbilities.SelfTarget(Right) && !(ClassAbilities.AllyTarget(Right) && (Ally(mobile) || mobile == world.Player)))
        {
            Stop(world);
            return true;
        }
        _groundHeld = false;
        StopMovement(world);
        _target = 0;
        _rightHeld = true;
        _heldAbility = Right;
        _heldUnit = !groundAim && obj is Mobile enemy && (Right != CombatAbility.Raven || SpellTarget(Right, enemy)) ? enemy.Serial : 0;
        SendHeldAim(world);
        _nextHoldUpdate = Time.Ticks + CombatProtocol.HoldHeartbeatMs;
        return true;
    }
    public static void EndRightHold()
    {
        EndChannel(1);
        if (_rightHeld)
        {
            _rightHeld = false;
            _heldUnit = 0;
            Send(CombatRequest.ReleaseCast);
        }
    }
    private static void UpdateRightHold(World world)
    {
        if (!_rightHeld)
        {
            return;
        }
        if (!Mouse.RButtonPressed || !Client.Game.IsActive || !UIManager.IsMouseOverWorld
            || world.Player.IsDead || world.TargetManager.IsTargeting || Client.Game.UO.GameCursor.ItemHold.Enabled
            || Right != _heldAbility || Right == CombatAbility.Teeth && TeethRank == 0)
        {
            EndRightHold();
            return;
        }
        if (unchecked((int)(Time.Ticks - _nextHoldUpdate)) >= 0)
        {
            _nextHoldUpdate = Time.Ticks + CombatProtocol.HoldHeartbeatMs;
            SendHeldAim(world);
        }
    }
    private static void SendHeldAim(World world)
    {
        if (_heldAbility == CombatAbility.Telekinesis)
        {
            if (SelectedObject.Object is Entity entity)
            { Send(CombatRequest.HoldCast, entity.Serial, _heldAbility, entity.X, entity.Y, entity.Z); }
            return;
        }
        if (ClassAbilities.ItemTarget(_heldAbility))
        {
            if (SelectedObject.Object is Item { IsCorpse: false } item)
            { Send(CombatRequest.HoldCast, item.Serial, _heldAbility, item.X, item.Y, item.Z); }
            return;
        }
        if (ClassAbilities.SelfTarget(_heldAbility))
        { Send(CombatRequest.HoldCast, 0, _heldAbility, world.Player.X, world.Player.Y, world.Player.Z); return; }
        if (_heldAbility == CombatAbility.Teleport || ClassAbilities.DemonSummon(_heldAbility))
        { SendPointAim(world, CombatRequest.HoldCast, _heldAbility); return; }
        // Explosions resolve the closest usable corpse server-side,
        // including when the renderer still hovers a spent lootable corpse.
        if (_heldAbility is CombatAbility.CorpseExplosion or CombatAbility.PoisonExplosion or CombatAbility.FindItem)
        { SendPointAim(world, CombatRequest.HoldCast, _heldAbility); return; }
        if (ClassAbilities.SkeletonSummon(_heldAbility))
        {
            Send(CombatRequest.HoldCast, ability: _heldAbility);
            return;
        }
        if (ClassAbilities.CorpseTarget(_heldAbility))
        {
            // The server resolves the nearest usable corpse at the aim point.
            SendPointAim(world, CombatRequest.HoldCast, _heldAbility);
            return;
        }
        if (_heldUnit != 0)
        {
            var unit = world.Mobiles.Get(_heldUnit);
            if (!SpellTarget(_heldAbility, unit) && !(ClassAbilities.AllyTarget(_heldAbility) && (Ally(unit) || unit == world.Player)))
            {
                EndRightHold();
                return;
            }
            Send(CombatRequest.HoldCast, unit.Serial, _heldAbility, unit.X, unit.Y, unit.Z);
            return;
        }
        if (_heldAbility != CombatAbility.Raven && SelectedObject.Object is Mobile friendly
            && !SpellTarget(_heldAbility, friendly) && !ClassAbilities.AllyTarget(_heldAbility))
        {
            EndRightHold();
            return;
        }
        SendPointAim(world, CombatRequest.HoldCast, _heldAbility);
    }
    private static void SendPointAim(World world, CombatRequest action, CombatAbility ability)
    {
        if (ability == CombatAbility.Teleport)
        {
            if (ClassBeltClient.TryAim(world, out var tx, out var ty, out var tz)) { Send(action, 0, ability, tx, ty, tz); }
            return;
        }
        if (SelectedObject.Object is GameObject point)
        {
            Send(action, 0, ability, point.X, point.Y, point.Z);
            return;
        }
        // Empty/undrawn world pixels still specify a direction in the isometric plane.
        var camera = Client.Game.Scene.Camera;
        var mouse = camera.MouseToWorldPosition();
        var center = camera.ScreenToWorld(new Microsoft.Xna.Framework.Point(camera.Bounds.Width / 2, camera.Bounds.Height / 2));
        var dx = mouse.X - center.X;
        var dy = mouse.Y - center.Y;
        var x = Math.Clamp(world.Player.X + (dx + dy) / 44, 0, ushort.MaxValue);
        var y = Math.Clamp(world.Player.Y + (dy - dx) / 44, 0, ushort.MaxValue);
        Send(action, 0, ability, (ushort)x, (ushort)y, world.Player.Z);
    }
    private static void Send(CombatRequest action, uint serial = 0, CombatAbility ability = CombatAbility.None,
        ushort x = 0, ushort y = 0, sbyte z = 0, byte crossing = 0)
    {
        int length = 11 + CombatProtocol.PayloadLength(action);
        var writer = new StackDataWriter(length);
        writer.WriteUInt8(0xBF);
        writer.WriteUInt16BE((ushort)length);
        writer.WriteUInt16BE(CombatProtocol.SubCommand);
        writer.WriteUInt8(CombatProtocol.Version);
        writer.WriteUInt8((byte)action);
        writer.WriteUInt32BE(++_sequence);
        if (action == CombatRequest.MovementMode)
        {
            writer.WriteUInt8((byte)serial);
        }
        else if (action is CombatRequest.Attack or CombatRequest.CrossDoor)
        {
            writer.WriteUInt32BE(serial);
            if (action == CombatRequest.CrossDoor)
                writer.WriteUInt8(crossing);
        }
        else if (action is CombatRequest.Cast or CombatRequest.HoldCast or CombatRequest.HoldAttack)
        {
            writer.WriteUInt8((byte)ability);
            writer.WriteUInt32BE(serial);
            writer.WriteUInt16BE(x);
            writer.WriteUInt16BE(y);
            writer.WriteUInt8((byte)z);
        }
        NetClient.Socket.Send(writer.BufferWritten);
        writer.Dispose();
    }
}
