using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// First-person controls: movement, mouse look, shooting, recoil, scope, the view model (with its draw and the inspect
/// on F, <see cref="ViewModelInspect"/>), grenades, and the bomb (E to plant or defuse, G to drop it). Input comes from
/// <see cref="GameInput"/> (keyboard and mouse, or the touch controls on a phone). In a LAN game as a client the shots
/// and actions go to the host.
/// </summary>
[RequireComponent(typeof(CharacterController), typeof(Combatant))]
public class PlayerController : MonoBehaviour, ICombatantController
{
    public static float MouseSensitivity = 2f;

    const float Gravity = -20f;
    const float JumpSpeed = 6.6f;
    const float StandHeight = Combatant.StandHeight;
    const float CrouchHeight = Combatant.CrouchHeight;
    const float StepHeight = 0.45f;
    const float NormalFov = 75f;
    static readonly Vector3 ViewModelOffset = new Vector3(0.2f, -0.2f, 0.52f);
    static readonly Vector3 RightSleeveEnd = new Vector3(0.32f, -0.40f, 0.13f);
    static readonly Vector3 LeftSleeveEnd = new Vector3(-0.28f, -0.39f, 0.16f);

    public Combatant Self { get; private set; }
    public bool IsScoped { get; private set; }
    public float CurrentSpread { get; private set; }
    public bool UseHeld { get; private set; }   // E: plant or defuse
    public int Jumps { get; private set; }      // how many times the player has jumped (the tutorial asks for one)

    CharacterController controller;
    NavMeshObstacle obstacle;
    float size = 1f;                          // Self.Size as it is applied now: half for whoever hides in hide and seek
    Transform head;
    Transform inHands;                        // the view model's space: the head's, as big as the player is
    Transform viewModel;
    Transform heldModel;
    FirstPersonHands hands;
    KarambitSpin karambit;
    Balisong balisong;
    KnifeTricks tricks;               // the Bayonet's or the Kukri's, or null
    Vector3 rightGrip, supportGrip;
    Camera cam;
    Vector3 velocity;
    float yaw, pitch, recoil, sprayHeat, kick;
    float lastShotTime = -1f, stepTimer, rescopeAt = -1f;
    bool crouching;

    // F: the inspect, and the draw when a weapon comes out. Only how the gun looks in your hands: nothing goes over the
    // network, and bots and other players are not touched.
    readonly ViewModelInspect inspect = new ViewModelInspect();
    IViewModelMoves moves;                    // the model's own moves in the hands (the karambit's spin), or null
    Vector3 handPivot;                        // where the hand holds the gun: the inspect turns it about this point
    float viewTime;                           // the view model's clock: it stops while paused, as the models' own moves do
                                              // (a network game runs on behind the pause menu)
    float ownInspectUntil, ownDrawUntil;      // when the model's own inspect / draw is over (viewTime)
    float knifeSwingAt = -1f;
    bool testInspectDue;                      // -ds-inspect: inspect this gun as soon as it is in hand

    // A grenade in the hand (HandleGrenade): the pin out, thrown near or far, how far the arm is drawn back (0 to 1), and
    // when the pin was pulled and the grenade thrown (viewTime; -1: not).
    bool pinPulled, nearThrow;
    float armBack, pinAt = -1f, threwAt = -1f;

    public void Setup(Camera camera)
    {
        Self = GetComponent<Combatant>();
        controller = GetComponent<CharacterController>();
        controller.stepOffset = StepHeight;   // for the small ones too: the stairs are the same
        controller.slopeLimit = 50f;

        head = new GameObject("Head").transform;
        head.SetParent(transform, false);
        Self.Eye = head;
        inHands = new GameObject("In hands").transform;
        inHands.SetParent(head, false);
        viewModel = new GameObject("ViewModel").transform;
        viewModel.SetParent(inHands, false);

        // Lets bots path around the player instead of walking through them.
        obstacle = gameObject.AddComponent<NavMeshObstacle>();
        obstacle.shape = NavMeshObstacleShape.Capsule;
        ApplySize();

        cam = camera;
        Self.WeaponChanged += RefreshViewModel;
        Self.Died += OnDied;
        AttachCamera();
    }

    public void Respawn(Vector3 position, float facingYaw)
    {
        controller.enabled = false;
        transform.SetPositionAndRotation(position, Quaternion.Euler(0f, facingYaw, 0f));
        controller.enabled = true;
        yaw = facingYaw;
        pitch = recoil = sprayHeat = kick = 0f;
        knifeSwingAt = -1f;
        velocity = Vector3.zero;
        IsScoped = false;
        rescopeAt = -1f;
        crouching = false;
        TouchControls.StandUp();
        ApplySize();
        AttachCamera();
        StopInspect();   // the draw of the round's gun (just handed out) plays on
        testInspectDue = ViewModelInspect.HoldInspectAt >= 0f;
    }

    // As big as this player is now (Combatant.Size), standing: what has to fit through the gaps, the eyes, and the hands with
    // what they hold (else a knife would reach into every wall).
    void ApplySize()
    {
        size = Self.Size;
        controller.radius = 0.35f * size;
        controller.skinWidth = 0.08f * size;
        SetHeight(StandHeight * size);
        inHands.localScale = Vector3.one * size;
        obstacle.radius = 0.35f * size;
        obstacle.height = StandHeight * size;
        obstacle.center = new Vector3(0f, StandHeight * size / 2f, 0f);
    }

    void AttachCamera()
    {
        cam.transform.SetParent(head, false);
        cam.transform.localPosition = Vector3.zero;
        cam.transform.localRotation = Quaternion.identity;
        cam.fieldOfView = NormalFov;
        viewModel.gameObject.SetActive(true);
    }

    void OnDied(Combatant killer)
    {
        controller.enabled = false;
        IsScoped = false;
        UseHeld = false;
        StopInspect(true);
        viewModel.gameObject.SetActive(false);
        cam.transform.SetParent(null, true);
    }

    /// <summary>Joined a LAN game during a round: spectate until the next one.</summary>
    public void ForceDead() => OnDied(null);

    /// <summary>Freecam (FreeCam): where the player's eyes are, the middle of its leash in LAN and online games.</summary>
    public Vector3 EyePosition => head.position;

    /// <summary>Freecam is on: the camera out of the head (a new round puts it back in), the gun out of sight, no scope
    /// and no inspect.</summary>
    public void LeaveView()
    {
        if (cam.transform.parent == null) return;
        cam.transform.SetParent(null, true);
        IsScoped = false;
        StopInspect(true);
        viewModel.gameObject.SetActive(false);
    }

    /// <summary>Freecam is off: back in the head if the player is alive (else the spectator camera takes over).</summary>
    public void ResumeView()
    {
        if (Self.IsAlive) AttachCamera();
    }

    void Update()
    {
        UseHeld = false;
        if ((shownSkins != WeaponSkins.Version || shownGloves != GloveSkins.Version || shownCharacter != Self.CharacterSkin || shownTeam != Self.Team)
            && Self.Current != null)
            BuildViewModel(false);
        else if (shownStickerVersion != WeaponStickers.Version && Self.Current != null)
        {
            // Stickers chosen, or the host's list of them came: built again only if this gun's letters changed.
            shownStickerVersion = WeaponStickers.Version;
            if (WeaponStickers.Of(Self, Self.Current) != shownStickers) BuildViewModel(false);
        }
        if (!Self.IsAlive) return;
        if (size != Self.Size) ApplySize();
        var gm = GameManager.Instance;
        if (gm.IsPaused) return;
        if (testInspectDue && Self.Current != null)
        {
            testInspectDue = false;
            StartInspect();
        }

        bool inRound = gm.State == MatchState.Freeze || gm.State == MatchState.Live || gm.State == MatchState.RoundEnd;
        // Flying: the keys move the camera. The seeker stands still while the others hide.
        bool hasControl = inRound && !gm.BuyMenuOpen && !gm.ConsoleOpen && !FreeCam.On && !gm.SeekerWaits(Self);
        bool canAct = hasControl && gm.State != MatchState.Freeze;

        if (hasControl) Look();
        ApplyView();
        if (canAct) HandleBomb(gm);
        // F: look the gun in hand over (in freeze time too, as in CS:GO), but not while planting or defusing.
        if (hasControl && GameInput.InspectDown && gm.Bomb.User != Self) StartInspect();
        // Planting or defusing keeps you in place (looking around is fine).
        Move(canAct && gm.Bomb.User != Self);
        if (canAct) HandleWeapons();
        else pinPulled = false;
        CurrentSpread = ComputeSpread(Self.Current);
        Recover();
        UpdateViewModel();
    }

    // -ds-scope: a scoped weapon stays scoped (screenshots of the scope).
    static readonly bool ForceScope = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-ds-scope") >= 0;

    void HandleBomb(GameManager gm)
    {
        UseHeld = GameInput.UseHeld;
        if (UseHeld && !Self.IsMirror) gm.Bomb.HoldUse(Self);
        if (GameInput.UseDown && gm.Hiding) gm.SayReady();
        if (GameInput.UseDown && !BombJobHere(gm))
        {
            // E next to a gun on the ground: take it (it swaps for the one of that kind carried). If it comes into the
            // hands, building its model ends the inspect.
            var gun = gm.Drops.Nearest(Self, WeaponDrops.SwapRadius);
            if (gun != null)
            {
                if (Self.IsMirror) gm.Net.SendAction(NetAction.PickUp, gun.Id);
                else gm.Drops.PickUp(Self, gun.Id);
            }
        }
        if (GameInput.DropDown)
        {
            // G drops the gun in hand; with the knife (or a grenade) in hand, the bomb (the knife's inspect plays on).
            var current = Self.Current;
            if (current == null || current.Data.IsMelee || current.Data.IsGrenade)
            {
                if (Self.IsMirror) gm.Net.SendAction(NetAction.DropBomb, 0);
                else gm.Bomb.Drop(Self);
            }
            else if (Self.IsMirror) gm.Net.SendAction(NetAction.DropWeapon, (int)current.Data.Slot);
            else gm.Drops.Drop(Self, current.Data.Slot);
        }
    }

    // E plants or defuses here, so it does not take a gun lying on the site at the same time.
    bool BombJobHere(GameManager gm)
    {
        var bomb = gm.Bomb;
        return (bomb.State == BombState.Carried && bomb.Carrier == Self && gm.Map.SiteAt(transform.position) != null)
               || (bomb.State == BombState.Planted && Self.Team == Team.Swat
                   && Vector3.Distance(transform.position, bomb.Position) < BombManager.DefuseRadius);
    }

    void Look()
    {
        float scope = IsScoped ? LookSettings.ScopeShare : 1f;   // Settings: scope sensitivity
        Vector2 look = GameInput.Look(MouseSensitivity * scope);
        // Phones with gyro aim on (Settings): turning the phone turns the view too, scoped by the same share.
        look += GyroAim.Take(LookSettings.GyroSensitivity * scope);
        yaw += look.x;
        pitch = Mathf.Clamp(pitch - look.y, -85f, 85f);
        // Aimbot (Cheats): the view swings onto the head of the nearest enemy in sight.
        if (Cheats.AimbotOn && Cheats.AimbotTarget(GameManager.Instance, Self, cam.transform.position, cam.transform.forward) is Vector3 head)
        {
            Vector3 to = head - cam.transform.position;
            float wantPitch = -Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg;
            float t = 1f - Mathf.Exp(-25f * Time.deltaTime);
            yaw = Mathf.LerpAngle(yaw, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, t);
            pitch = Mathf.Clamp(Mathf.Lerp(pitch, wantPitch + recoil, t), -85f, 85f);   // the view is pitch - recoil
        }
    }

    void ApplyView()
    {
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        head.localRotation = Quaternion.Euler(pitch - recoil, 0f, 0f);
        float fov = IsScoped ? Self.Current.Data.ZoomFov : NormalFov;
        cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, fov, 1f - Mathf.Exp(-25f * Time.deltaTime));
    }

    void Move(bool canMove)
    {
        float dt = Time.deltaTime;
        Vector2 stick = GameInput.Move;
        Vector3 input = canMove ? new Vector3(stick.x, 0f, stick.y) : Vector3.zero;
        input = Vector3.ClampMagnitude(input, 1f);
        if (Cheats.FlyOn || Cheats.NoClipOn)
        {
            // Fly (Cheats): no gravity, twice as fast; jump goes up, crouch goes down.
            Vector3 flying = transform.rotation * input * Self.Current.Data.MoveSpeed * 2f;
            float up = canMove ? (GameInput.JumpHeld ? 1f : 0f) - (GameInput.CrouchHeld ? 1f : 0f) : 0f;
            velocity = Vector3.Lerp(velocity, new Vector3(flying.x, up * 9f, flying.z), 1f - Mathf.Exp(-8f * dt));
            crouching = false;
            if (Cheats.NoClipOn)
            {
                // No clip: the same, through walls, floors and roofs (the controller is off while it moves).
                controller.enabled = false;
                transform.position += velocity * dt;
                controller.enabled = true;
            }
            else controller.Move(velocity * dt);
            SetHeight(Mathf.MoveTowards(controller.height, StandHeight * size, 5f * size * dt));
            return;
        }
        crouching = (canMove && GameInput.CrouchHeld) || (size < 1f && !RoomToStand());
        bool walking = canMove && GameInput.WalkHeld;

        float speed = Self.Current.Data.MoveSpeed * (crouching ? 0.42f : walking ? 0.52f : 1f) * (IsScoped ? 0.55f : 1f);
        Vector3 wish = transform.rotation * input * speed;
        bool grounded = controller.isGrounded;

        var horizontal = new Vector3(velocity.x, 0f, velocity.z);
        horizontal = Vector3.Lerp(horizontal, wish, 1f - Mathf.Exp(-(grounded ? 14f : 2.5f) * dt));
        if (grounded)
        {
            if (velocity.y < 0f) velocity.y = -2f;
            if (canMove && GameInput.JumpDown)
            {
                velocity.y = JumpSpeed;
                Jumps++;
            }
        }
        velocity.y += Gravity * dt;
        velocity = new Vector3(horizontal.x, velocity.y, horizontal.z);

        var flags = size < 1f ? MoveSmall(velocity * dt) : controller.Move(velocity * dt);
        if ((flags & CollisionFlags.Above) != 0 && velocity.y > 0f) velocity.y = 0f;
        SetHeight(Mathf.MoveTowards(controller.height, (crouching ? CrouchHeight : StandHeight) * size, 5f * size * dt));

        // Running footsteps are loud: they play for you and alert nearby enemies. Walking (Shift) is silent.
        if (grounded && !walking && !crouching && horizontal.magnitude > 3.5f)
        {
            stepTimer -= dt;
            if (stepTimer <= 0f)
            {
                stepTimer = 0.36f;
                SoundFX.Play(SoundFX.Step, transform.position, 0.35f, Random.Range(0.85f, 1.1f), false);
                GameManager.Instance.ReportNoise(transform.position, Self.Team, 15f);
            }
        }
    }

    // The controller lifts itself by the height of a step before it moves, so it does not get under anything lower than
    // that and itself together. The small ones go without it first, and up a step only where they get no farther.
    CollisionFlags MoveSmall(Vector3 way)
    {
        Vector3 from = transform.position;
        controller.stepOffset = 0.02f;
        var flags = controller.Move(way);
        controller.stepOffset = StepHeight;
        Vector3 left = from + way - transform.position;
        left.y = 0f;
        if (left.sqrMagnitude < 0.1f * (way.x * way.x + way.z * way.z)) return flags;
        if ((flags & CollisionFlags.Below) != 0) left.y = way.y;   // still on the ground after it
        return flags | controller.Move(left);
    }

    void SetHeight(float height)
    {
        controller.height = height;
        controller.center = new Vector3(0f, height / 2f, 0f);
        Self.Height = height;
        head.localPosition = new Vector3(0f, height - 0.15f * size, 0f);
    }

    // Whether there is room to stand up: under something low the small ones stay crouched (they fit under a lot).
    bool RoomToStand()
    {
        float more = StandHeight * size - controller.height;
        if (more < 0.001f) return true;
        float radius = controller.radius * 0.9f;
        Vector3 top = transform.position + Vector3.up * (controller.height - controller.radius);
        return !Physics.SphereCast(top, radius, Vector3.up, out _, more + controller.radius - radius + controller.skinWidth, Ballistics.EnvironmentMask, QueryTriggerInteraction.Ignore);
    }

    void HandleWeapons()
    {
        if (GameInput.SlotDown is WeaponSlot slot)
        {
            // All weapons (Cheats): 1 / 2 with that slot in hand (or empty) takes the next rifle / pistol.
            if (Cheats.AllWeaponsOn && slot != WeaponSlot.Knife && (Self.Get(slot) == null || Self.Current.Data.Slot == slot))
                TakeWeapon(Cheats.NextWeapon(Self.Get(slot)?.Data, 1, slot));
            else SwitchTo(slot);
        }
        if (GameInput.GrenadeDown && Self.NextGrenade()) IsScoped = false;
        if (GameInput.LastWeaponDown && Self.EquipPrevious()) IsScoped = false;
        int cycle = GameInput.WeaponCycle;
        if (cycle != 0)
        {
            // All weapons: the mouse wheel (the phone's weapon button) goes through every weapon, not just the three slots.
            if (Cheats.AllWeaponsOn) TakeWeapon(Cheats.NextWeapon(Self.Current.Data, cycle));
            else CycleWeapon(cycle);
        }
        if (GameInput.ReloadDown && Self.StartReload()) IsScoped = false;

        var weapon = Self.Current;
        var data = weapon.Data;
        if (data.IsGrenade)
        {
            HandleGrenade(weapon);
            return;
        }
        if (GameInput.AltFireDown)
        {
            if (data.ZoomFov > 0f && !Self.IsReloading)
            {
                IsScoped = !IsScoped;
                rescopeAt = -1f;
            }
            else if (data.SelectFire)
            {
                weapon.AutoMode = !weapon.AutoMode;
                SoundFX.Play(SoundFX.DryFire, transform.position, 0.5f, 1.4f, false);
                if (Self.IsMirror)
                {
                    Self.HoldPrediction();
                    GameManager.Instance.Net.SendAction(NetAction.AutoMode, weapon.AutoMode ? 1 : 0);
                }
            }
        }
        if (ForceScope && data.ZoomFov > 0f && !Self.IsReloading) IsScoped = true;
        Self.Scoped = IsScoped;   // the state this frame's shot is fired in (for "noscope")
        if (rescopeAt > 0f && Time.time >= rescopeAt)
        {
            rescopeAt = -1f;
            IsScoped = data.ZoomFov > 0f && !Self.IsReloading;
        }

        bool trigger = weapon.IsAutomatic ? GameInput.FireHeld : GameInput.FireDown;
        if (trigger)
        {
            // A gun handed out at once (a new round, a respawn) can fire during its draw.
            bool drawCut = inspect.Drawing && Self.CanFire;
            if (inspect.Inspecting || viewTime < ownInspectUntil || drawCut)
            {
                // Firing ends the inspect (and the draw) at once, and the shot leaves the gun where it is held, not where
                // it was shown.
                StopInspect(true);
                if (drawCut) inspect.EndDraw();
                PlaceViewModel(0f);
            }
            if (!data.IsMelee && weapon.Mag == 0)
            {
                if (GameInput.FireDown)
                {
                    SoundFX.Play(SoundFX.DryFire, transform.position, 0.5f, 1f, false);
                    Self.StartReload();
                }
            }
            else if (Self.TryFire(cam.transform.forward, ComputeSpread(weapon)))
            {
                StopInspect(true);   // a model's own draw too (the knife snaps into the hand)
                lastShotTime = Time.time;
                recoil += data.Recoil;
                sprayHeat = Mathf.Min(sprayHeat + data.Recoil * 0.5f, 4f);
                kick = 1f;
                if (data.IsMelee)
                {
                    knifeSwingAt = viewTime;
                    if (tricks != null) tricks.NextHit();
                }
                if (IsScoped)
                {
                    // Bolt-action: drop out of the scope after each shot and come back once it is chambered.
                    IsScoped = false;
                    rescopeAt = Time.time + data.FireInterval * 0.8f;
                }
            }
        }

        if (!data.IsMelee && weapon.Mag == 0 && weapon.Reserve > 0 && !Self.IsReloading && !GameInput.FireHeld)
            Self.StartReload();
    }

    // Fire held pulls the pin (right click: for a near throw), let go throws it: where you look, a little upwards. Taking
    // out something else before that puts the pin back.
    void HandleGrenade(WeaponInstance grenade)
    {
        Self.Scoped = IsScoped = false;
        bool fire = GameInput.FireHeld, near = GameInput.AltFireHeld;
        if (threwAt >= 0f)
        {
            // Thrown: the gun comes back in a moment. It did not go (the host said no, as at the round's end): it is still here.
            if (viewTime - threwAt < 1.2f || grenade.Mag <= 0) return;
            threwAt = -1f;
            BuildViewModel(false);
        }
        if (!pinPulled)
        {
            if (grenade.Mag <= 0 || !(GameInput.FireDown || GameInput.AltFireDown)) return;
            StopInspect(true);
            pinPulled = true;
            nearThrow = !fire;
            pinAt = viewTime;
            SoundFX.Play(SoundFX.DryFire, transform.position, 0.35f, 1.7f, false);
            ShowPin(false);
        }
        if (fire || near)
        {
            nearThrow = !fire;
            return;
        }
        if (!Self.TryFire(cam.transform.forward, nearThrow ? 1f : 0f)) return;   // let go while it still came out: it goes when it can
        pinPulled = false;
        threwAt = viewTime;
        if (heldModel != null) heldModel.gameObject.SetActive(false);
    }

    // The pin's ring in the grenade; without it the molotov's rag burns.
    void ShowPin(bool there)
    {
        if (heldModel == null || heldModel.childCount == 0) return;
        var model = heldModel.GetChild(0);
        if (model.Find(GrenadeModels.Pin) is Transform pin) pin.gameObject.SetActive(there);
        if (model.Find(GrenadeModels.Flame) is Transform flame) flame.gameObject.SetActive(!there);
    }

    float ComputeSpread(WeaponInstance weapon)
    {
        var data = weapon.Data;
        if (data.IsMelee || data.IsGrenade) return 0f;
        float speed = new Vector2(velocity.x, velocity.z).magnitude;
        if (weapon.FirstShotReady && controller.isGrounded && speed <= 0.1f) return 0f;
        float spread = (weapon.Spread + data.MoveSpread * Mathf.InverseLerp(1.8f, 5.5f, speed)) * weapon.RestFactor() + sprayHeat;
        if (!controller.isGrounded) spread += 6f;
        if (crouching) spread *= 0.7f;
        // No-scope shots are allowed: a little less accurate than scoped, but standing still they hit.
        if (data.ZoomFov > 0f && !IsScoped) spread += 1.5f;
        return spread * (controller.isGrounded ? data.MovingSpreadMultiplier(speed, crouching, IsScoped) : 1f);
    }

    void Recover()
    {
        float sinceShot = Time.time - lastShotTime;
        recoil = Mathf.MoveTowards(Mathf.Min(recoil, 12f), 0f, (sinceShot > 0.15f ? 10f : 2f) * Time.deltaTime);
        sprayHeat = Mathf.MoveTowards(sprayHeat, 0f, (sinceShot > 0.2f ? 8f : 0.5f) * Time.deltaTime);
        kick = Mathf.MoveTowards(kick, 0f, 10f * Time.deltaTime);
    }

    void SwitchTo(WeaponSlot slot)
    {
        if (!Self.Equip(slot)) return;
        IsScoped = false;
        rescopeAt = -1f;
    }

    void TakeWeapon(WeaponData weapon)
    {
        if (weapon.IsMelee)
        {
            SwitchTo(WeaponSlot.Knife);
            return;
        }
        Cheats.TakeWeapon(GameManager.Instance, weapon);
        IsScoped = false;
        rescopeAt = -1f;
    }

    // The next of the rifle, pistol, knife and, with the wheel, each kind of grenade there is (a phone has a button of its
    // own for those).
    void CycleWeapon(int step)
    {
        var grenades = WeaponData.GrenadesShown;
        int places = GameInput.Touch ? 3 : 3 + grenades.Length;
        int index = Self.Current.Data.IsGrenade ? 3 + System.Array.IndexOf(grenades, Self.Current.Data) : (int)Self.Current.Data.Slot;
        if (index >= places) index = 2;
        for (int i = 1; i < places; i++)
        {
            int next = ((index + step * i) % places + places) % places;
            if (next > 2)
            {
                if (!Self.EquipGrenade(grenades[next - 3].Grenade)) continue;
                IsScoped = false;
                rescopeAt = -1f;
                return;
            }
            if (Self.Get((WeaponSlot)next) == null) continue;
            SwitchTo((WeaponSlot)next);
            return;
        }
    }

    void RefreshViewModel()
    {
        IsScoped = false;
        knifeSwingAt = -1f;
        rescopeAt = -1f;   // a new gun in hand (Q, the wheel, a pickup) does not scope back in for the old one
        pinPulled = false;
        pinAt = threwAt = -1f;
        armBack = 0f;
        BuildViewModel(true);
    }

    int shownSkins;
    int shownGloves;
    string shownCharacter;   // the character whose hands are shown (CharacterHands), and their side
    Team shownTeam;
    int shownStickerVersion;
    string shownStickers = "";
    List<Renderer> loadedRound;   // the round that shows in the launcher (the Birthday RPG's bitcoin), or null

    // The gun in the hands, with its own skin: a gun picked up from someone keeps theirs (on a network client the host
    // says which skin each gun has). `draw`: it has just come out (not only a skin that arrived), so it plays the draw.
    void BuildViewModel(bool draw)
    {
        shownSkins = WeaponSkins.Version;
        shownGloves = GloveSkins.Version;
        shownCharacter = Self.CharacterSkin;
        shownTeam = Self.Team;
        shownStickerVersion = WeaponStickers.Version;
        // Only a skin that arrived: the hand's inspect plays on, unless the old model was playing its own (the new one
        // starts still).
        if (draw || viewTime < ownInspectUntil) inspect.Stop();
        moves = null;
        heldModel = null;
        hands = null;
        karambit = null;
        balisong = null;
        tricks = null;
        ownInspectUntil = ownDrawUntil = 0f;
        for (int i = viewModel.childCount - 1; i >= 0; i--) Destroy(viewModel.GetChild(i).gameObject);
        if (Self.Current == null) return;
        var data = Self.Current.Data;
        var skin = WeaponSkins.SkinOf(Self, Self.Current);
        shownStickers = WeaponStickers.Of(Self, Self.Current);
        var root = WeaponModels.Build(data, viewModel, false, out var muzzle, skin, shownStickers);
        heldModel = root;
        Self.Muzzle = muzzle;
        // The karambit spins on its finger ring in your hands (only here: the body and the menus keep it still).
        if (KarambitSpin.IsKarambit(data, skin))
        {
            karambit = root.gameObject.AddComponent<KarambitSpin>();
            karambit.Setup(root);
        }
        KnifeTricks.AddTo(root, data, skin);   // so do the Bayonet and the Kukri their tricks
        // A model that moves itself (the karambit, the balisong) plays its own draw and inspect: looked for once, here.
        moves = root.GetComponentInChildren<IViewModelMoves>(true);
        balisong = moves as Balisong;
        tricks = moves as KnifeTricks;
        loadedRound = WeaponModels.LoadedRound(root);
        handPivot = ViewModelInspect.HandPivot(data, root);
        if (threwAt >= 0f) root.gameObject.SetActive(false);   // a grenade that has left the hand
        else if (pinPulled) ShowPin(false);
        hands = FirstPersonHands.Create(viewModel, Self.Team, Self.CharacterSkin);
        SetGripPositions(data, muzzle.localPosition.z);
        testInspectDue = ViewModelInspect.HoldInspectAt >= 0f;
        if (draw)
        {
            inspect.StartDraw();
            if (moves != null) ownDrawUntil = viewTime + moves.Draw();
        }
        // A change can arrive from the network after UpdateViewModel has already run this frame.
        PlaceViewModel(0f);
        PoseHands();
    }

    // F (again: from the start): the inspect of the gun in hand, the model's own when it has one (the karambit's spin).
    // Not while it is busy: scoped, reloading, or a bolt-action working its bolt before it scopes in again.
    void StartInspect()
    {
        if (Self.Current == null || IsScoped || rescopeAt > 0f || Self.IsReloading) return;
        float own = 0f;
        if (moves != null)
        {
            own = moves.Inspect();
            ownInspectUntil = viewTime + own;
            ownDrawUntil = 0f;   // it took the place of a draw still playing
        }
        inspect.StartInspect(Self.Current.Data, own);
    }

    // Firing, reloading, scoping, dying or respawning ends the inspect at once (switching, dropping or taking a gun builds
    // a new model). `draw`: the gun is used, so the model's own draw ends too (the knife snaps into the hand).
    void StopInspect(bool draw = false)
    {
        inspect.Stop();
        bool own = viewTime < ownInspectUntil || (draw && viewTime < ownDrawUntil);
        ownInspectUntil = 0f;
        if (draw) ownDrawUntil = 0f;
        if (own && moves != null) moves.Stop();
    }

    /// <summary>Tests: the knife's own draw, inspect or hit number <paramref name="i"/>, now (KnifeTricks); its name and length,
    /// or null when the knife in hand has none.</summary>
    internal (string Name, float Length)? ShowTrick(string what, int i)
    {
        if (tricks == null || i >= tricks.Count(what)) return null;
        var next = tricks.Next(what, i);
        if (what == "draw") BuildViewModel(true);
        else if (what == "inspect") StartInspect();
        else
        {
            StopInspect(true);
            knifeSwingAt = viewTime;
            tricks.NextHit();
        }
        return next;
    }

    void UpdateViewModel()
    {
        // Reloading or scoping ends the inspect at once (firing does in HandleWeapons).
        if ((Self.IsReloading || IsScoped) && (inspect.Inspecting || viewTime < ownInspectUntil)) StopInspect(true);
        PlaceViewModel(Time.deltaTime);
        viewModel.gameObject.SetActive(!IsScoped && !FreeCam.On);
        if (loadedRound == null || Self.Current == null) return;
        // It leaves with the shot; the reload puts the next one in while the hand is down there.
        bool there = Self.Current.Mag > 0 || (Self.IsReloading && Self.ReloadProgress > 0.5f);
        foreach (var part in loadedRound) part.enabled = there;
    }

    // The gun in the hands: bob, kick and the reload's dip, with the draw and the inspect (moved `deltaTime` on) on top.
    void PlaceViewModel(float deltaTime)
    {
        viewTime += deltaTime;
        float speed = new Vector2(velocity.x, velocity.z).magnitude;
        float bobAmount = controller.isGrounded ? Mathf.Clamp01(speed / 6f) : 0f;
        float t = Time.time * 9f;
        var bob = new Vector3(Mathf.Cos(t) * 0.012f, Mathf.Abs(Mathf.Sin(t)) * 0.015f, 0f) * bobAmount;
        Vector3 position = ViewModelOffset + bob + new Vector3(0f, 0f, -0.06f * kick);
        float reloadDip = Self.IsReloading ? Mathf.Sin(Self.ReloadProgress * Mathf.PI) * 35f : 0f;
        Quaternion rotation = Quaternion.Euler(-4f * kick + reloadDip, 0f, 0f);
        if (tricks != null && knifeSwingAt >= 0f)
        {
            tricks.Hit(viewTime - knifeSwingAt, out Vector3 moved, out Quaternion turned);
            position += moved;
            rotation *= turned;
        }
        else if (Self.Current?.Data.IsMelee == true && knifeSwingAt >= 0f)
        {
            float slash = Mathf.Sin(Mathf.Clamp01((viewTime - knifeSwingAt) / 0.23f) * Mathf.PI);
            position += new Vector3(-0.17f, 0.04f, 0.09f) * slash;
            rotation *= Quaternion.Euler(-8f * slash, -37f * slash, -19f * slash);
        }
        if (Self.Current?.Data.IsGrenade == true)
        {
            // The arm goes back over the shoulder with the pin out (down low for a near throw), and through with the throw.
            armBack = Mathf.MoveTowards(armBack, pinPulled ? 1f : 0f, deltaTime * (pinPulled ? 6f : 9f));
            float back = Mathf.SmoothStep(0f, 1f, armBack);
            position += (nearThrow ? new Vector3(0.02f, -0.06f, -0.1f) : new Vector3(0.05f, 0.09f, -0.14f)) * back;
            rotation *= Quaternion.Euler((nearThrow ? 22f : -34f) * back, 0f, (nearThrow ? 0f : -10f) * back);
            if (threwAt >= 0f)
            {
                float through = Mathf.Sin(Mathf.Clamp01((viewTime - threwAt) / 0.34f) * Mathf.PI);
                position += new Vector3(-0.1f, nearThrow ? 0.03f : 0.05f, 0.2f) * through;
                rotation *= Quaternion.Euler((nearThrow ? -18f : 32f) * through, 0f, 0f);
            }
        }
        // Moved in the view, and turned about the hand, so the gun turns in the hand.
        if (inspect.Pose(deltaTime, out Vector3 move, out Quaternion turn))
        {
            position += rotation * (handPivot - turn * handPivot) + move;
            rotation *= turn;
        }
        viewModel.SetLocalPositionAndRotation(position, rotation);
        if (heldModel != null)
        {
            Quaternion toss = inspect.TossRotation;
            Vector3 raised = Quaternion.Inverse(rotation) * inspect.TossOffset;
            heldModel.SetLocalPositionAndRotation(handPivot - toss * handPivot + raised, toss);
        }
    }

    void SetGripPositions(WeaponData data, float muzzleZ)
    {
        rightGrip = handPivot;
        if (data.IsMelee || data.IsGrenade) return;

        if (data.Slot == WeaponSlot.Secondary)
        {
            supportGrip = rightGrip + new Vector3(-0.035f, -0.033f, 0.025f);
            return;
        }

        // Primary models have different stock and barrel lengths. Keep the support hand near the fore-end.
        rightGrip = data.Id switch
        {
            "uzi" => new Vector3(0f, -0.08f, 0.04f),
            "mp5" => new Vector3(0f, -0.07f, -0.02f),
            "awp" => new Vector3(0f, -0.09f, 0.025f),
            "rpg" => new Vector3(0f, -0.09f, 0.05f),
            _ => rightGrip,
        };
        supportGrip = new Vector3(-0.015f, -0.041f, Mathf.Clamp(muzzleZ * 0.43f, 0.135f, 0.33f));
        if (data.Id == "rpg") supportGrip.y -= 0.024f;
    }

    // Read the butterfly and karambit poses after their own Update so the glove stays with the moving grip.
    void LateUpdate()
    {
        if (hands != null && viewModel.gameObject.activeInHierarchy && !GameManager.Instance.IsPaused) PoseHands();
    }

    void PoseHands()
    {
        var data = Self.Current.Data;
        Vector3 right = rightGrip;
        float release = inspect.ReleasedGrip;
        if (balisong != null) right = balisong.GripPosition(viewModel);
        if (karambit != null)
        {
            // Move along the handle toward the ring, leaving the ring clear in the held pose.
            Vector3 heldGrip = Vector3.Lerp(right, karambit.RingAtRest, 0.35f);
            Vector3 ringGrip = karambit.FingerPosition + new Vector3(0.012f, -0.022f, -0.036f);
            right = Vector3.Lerp(heldGrip, ringGrip, karambit.FingerLift);
            release = Mathf.Max(release, karambit.FingerLift * 0.48f);
        }

        Quaternion rightTurn = Quaternion.Euler(0f, 0f, data.IsMelee ? 14f : 0f);
        if (tricks != null)
        {
            tricks.RightHand(viewModel, out right, out rightTurn, out float open);
            release = Mathf.Max(release, open);
        }

        Vector3 rightEnd = viewModel.InverseTransformPoint(inHands.TransformPoint(RightSleeveEnd));
        Vector3 leftEnd = viewModel.InverseTransformPoint(inHands.TransformPoint(LeftSleeveEnd));
        hands.SetRight(right, rightTurn, rightEnd, release);

        if (data.IsMelee || data.IsGrenade)
        {
            // The free hand stays low and steadies the player as the right arm moves.
            Vector3 ready = new Vector3(-0.17f, -0.30f - 0.018f * kick, 0.44f);
            Vector3 left = viewModel.InverseTransformPoint(inHands.TransformPoint(ready));
            Quaternion guard = Quaternion.Inverse(viewModel.localRotation) * Quaternion.Euler(-14f, 23f, 36f);
            // It comes up to pull a grenade's pin.
            if (data.IsGrenade && pinAt >= 0f)
                left = Vector3.Lerp(left, right + new Vector3(-0.045f, 0.055f, 0f), Mathf.Sin(Mathf.Clamp01((viewTime - pinAt) / 0.32f) * Mathf.PI));
            if (tricks != null) tricks.LeftHand(viewModel, ref left, ref guard);
            hands.SetLeft(left, guard, leftEnd, 0.3f);
            return;
        }

        float reload = Self.ReloadProgress;
        float reach = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.04f, 0.28f, reload))
                    * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.74f, 1f, reload));
        float down = Mathf.Sin(Mathf.PI * Mathf.InverseLerp(0.21f, 0.64f, reload));
        float magazineZ = data.Slot == WeaponSlot.Secondary ? right.z + 0.015f : 0.11f;
        Vector3 reloadGrip = new Vector3(-0.052f, right.y - 0.085f - 0.075f * down, magazineZ);
        Vector3 support = Vector3.Lerp(supportGrip, reloadGrip, reach);
        Quaternion hold = Quaternion.Euler(-8f, 8f, data.Slot == WeaponSlot.Secondary ? 38f : 65f);
        Quaternion feed = Quaternion.Euler(30f * down, -15f, 35f);
        hands.SetLeft(support, Quaternion.Slerp(hold, feed, reach), leftEnd, reach * (0.22f + 0.38f * down));
    }
}
