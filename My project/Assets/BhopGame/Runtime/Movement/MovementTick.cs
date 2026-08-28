using UnityEngine;

namespace BhopGame.Movement
{
    /// <summary>
    /// Source gamemovement.cpp'nin saf (MonoBehaviour'suz) yeniden yazimi.
    /// Tum durum <see cref="MoveState"/> icinde; dunyaya tek erisim <see cref="IHullCaster"/>.
    /// Ayni fonksiyon hem client simulasyonunda hem headless testte hem de
    /// ileride server dogrulamasinda calisir.
    /// </summary>
    public static class MovementTick
    {
        /// <summary>Source DIST_EPSILON. Yuzeylerden her zaman bu kadar uzakta duruyoruz.</summary>
        public const float DistEpsilon = 0.03125f;

        // TryPlayerMove'un carpisma duzlemleri. Tek thread (main thread) — alloc'suz olsun diye statik.
        static readonly Vector3[] s_Planes = new Vector3[5];

        /// <summary>
        /// Tek bir 128 Hz tick'i simule eder. Sira PROMPT-bhop-online.md §2.2 ile birebir.
        /// </summary>
        public static void Simulate(ref MoveState s, MoveInput input, SourceMovementConfig cfg,
                                    IHullCaster caster, float dt, ILadderProbe ladders = null,
                                    IPushProbe pushes = null)
        {
            if (cfg == null || caster == null) return;

            float startFeetY = s.Position.y;
            bool startedGrounded = s.Grounded;

            Vector3 half = s.Ducking ? cfg.DuckedHalfExtents : cfg.StandingHalfExtents;

            // 0. Ic ice gecmeyi coz (harita geometrisi, teleport, spawn sonrasi).
            s.Position = caster.Depenetrate(s.Position, half);

            // 0b. Comelme/kalkma — hull degistigi icin zemin kontrolunden once.
            HandleDuck(ref s, input, cfg, caster);
            half = s.Ducking ? cfg.DuckedHalfExtents : cfg.StandingHalfExtents;

            // 0c. Merdiven. Kendi hareket modu: yercekimi yok, friction yok, ivme yok.
            if (HandleLadder(ref s, input, cfg, caster, ladders, half, dt)) return;

            // 1. CategorizePosition — yere degiyor mu?
            CategorizePosition(ref s, cfg, caster, half);

            // 2. Ziplama. Friction'dan ONCE, cunku zipladigimiz tick'te friction UYGULANMAZ.
            s.JumpedThisTick = false;
            bool jumpPressed = cfg.AutoHop ? input.JumpHeld : (input.JumpHeld && !s.JumpWasHeld);
            if (jumpPressed && s.Grounded)
            {
                s.Velocity.y = cfg.JumpImpulse;
                s.Grounded = false;
                s.JumpedThisTick = true;
            }
            s.JumpWasHeld = input.JumpHeld;

            // 3. Friction (yerde ve bu tick ziplanmadiysa).
            if (s.Grounded)
            {
                s.Velocity.y = 0f;
                if (!s.JumpedThisTick) ApplyFriction(ref s, cfg, dt);
            }

            // 4. wishDir / wishSpeed.
            Vector3 wishDir;
            float wishSpeed;
            ComputeWish(input, s, cfg, out wishDir, out wishSpeed);

            // 5. Ivme.
            if (s.Grounded) Accelerate(ref s, wishDir, wishSpeed, cfg.Accelerate, dt);
            else AirAccelerate(ref s, wishDir, wishSpeed, cfg, dt);

            // 6a. Yercekiminin ILK yarisi (hareketten once).
            bool airborneMove = !s.Grounded;
            if (airborneMove) s.Velocity.y -= cfg.Gravity * 0.5f * dt;

            ClampVelocity(ref s, cfg);

            // 6c. trigger_push — IKI MOD.
            //
            //  Launch (varsayilan): hacme girilince hiza BIR KEZ eklenir ve uzerinde
            //  KALIR. Hacimden cikinca kesilmez — kullanicinin istedigi "firlatma".
            //  Ayni hacim tekrar tetiklenmesin diye kimlik + bekleme suresi tutulur.
            //
            //  Carry (GoldSrc uyumlu): basevelocity olarak SADECE hareket suresince
            //  eklenir, hemen sonra geri cikarilir. Konveyor hissi; ivme ve friction
            //  saf hiz uzerinde calisir, itme birikmez.
            s.LaunchedThisTick = false;
            if (s.LaunchCooldown > 0f) s.LaunchCooldown -= dt;

            if (pushes != null && s.LaunchCooldown <= 0f)
            {
                Vector3 impulse;
                int volumeId;
                if (pushes.TryGetLaunch(s.Position, half, out impulse, out volumeId)
                    && volumeId != s.LastLaunchId)
                {
                    s.Velocity += impulse;
                    s.LastLaunchId = volumeId;
                    s.LaunchCooldown = cfg.LaunchRetriggerDelay;
                    s.LaunchedThisTick = true;

                    // Yukari firlatan bir hacim bizi zeminden koparmali; aksi halde
                    // WalkMove dikey bileseni sifirlar ve firlatma hicbir sey yapmaz.
                    if (impulse.y > 0f) s.Grounded = false;
                }
            }

            // Hacimden tamamen ciktiysak kimligi birak ki geri girince tekrar firlatsin.
            if (s.LastLaunchId != 0 && s.LaunchCooldown <= 0f)
            {
                Vector3 stillIn;
                int stillId;
                if (pushes == null || !pushes.TryGetLaunch(s.Position, half, out stillIn, out stillId)
                    || stillId != s.LastLaunchId)
                    s.LastLaunchId = 0;
            }

            s.BaseVelocity = pushes != null ? pushes.GetPushVelocity(s.Position, half) : Vector3.zero;
            s.Pushed = s.BaseVelocity.sqrMagnitude > 1e-6f;
            if (s.Pushed)
            {
                s.Velocity += s.BaseVelocity;
                if (s.BaseVelocity.y > 0f) s.Grounded = false;
            }

            // 7 + 8. Hareket.
            int bumps;
            if (s.Grounded) WalkMove(ref s, cfg, caster, half, dt, out bumps);
            else TryPlayerMove(ref s.Position, ref s.Velocity, half, cfg, caster, dt, out bumps);
            s.LastBumpCount = bumps;

            if (s.Pushed) s.Velocity -= s.BaseVelocity;

            // 6b. Yercekiminin IKINCI yarisi (hareketten sonra).
            if (airborneMove) s.Velocity.y -= cfg.Gravity * 0.5f * dt;

            ClampVelocity(ref s, cfg);

            // Hareket sonrasi zemin durumunu tazele.
            CategorizePosition(ref s, cfg, caster, half);
            if (s.Grounded) s.Velocity.y = 0f;

            // Basamak degisimi: yerde baslayip yerde biten bir tick'te ayaklarin
            // ANINDA degisen yuksekligi. StepMove/StayOnGround 18 unit'i tek tick'te
            // uyguladigi icin kamera bunu ham haliyle izlerse merdiven isinlanma gibi
            // hissedilir. Ziplama, merdiven ve dusus haric — orada dikey hareket gercek.
            s.LastStepChange = (startedGrounded && s.Grounded && !s.JumpedThisTick && !s.OnLadder)
                ? s.Position.y - startFeetY
                : 0f;
        }

        // ---------------------------------------------------------------- formuller

        /// <summary>PROMPT §2.3 Accelerate — yerdeki ivme.</summary>
        public static void Accelerate(ref MoveState s, Vector3 wishDir, float wishSpeed, float accel, float dt)
        {
            float current = Vector3.Dot(s.Velocity, wishDir);
            float add = wishSpeed - current;
            if (add <= 0f) return;

            float accelSpeed = accel * dt * wishSpeed * s.SurfaceFriction;
            if (accelSpeed > add) accelSpeed = add;

            s.Velocity += accelSpeed * wishDir;
        }

        /// <summary>
        /// PROMPT §2.3 AirAccelerate. Asimetri kasitli:
        /// add hesabi 30 ile clamp'li wishSpeed kullanir, accelSpeed clamp'siz olani.
        /// Strafe ile hiz kazanmanin matematiksel sebebi tam olarak budur — DEGISTIRME.
        /// </summary>
        public static void AirAccelerate(ref MoveState s, Vector3 wishDir, float wishSpeed,
                                         SourceMovementConfig cfg, float dt)
        {
            float wishSpd = Mathf.Min(wishSpeed, cfg.AirMaxWishSpeed);   // <-- clamp SADECE burada
            float current = Vector3.Dot(s.Velocity, wishDir);
            float add = wishSpd - current;
            if (add <= 0f) return;

            float accelSpeed = cfg.AirAccelerate * wishSpeed * dt * s.SurfaceFriction;  // <-- clamp'siz
            if (accelSpeed > add) accelSpeed = add;

            s.Velocity += accelSpeed * wishDir;
        }

        /// <summary>PROMPT §2.3 ApplyFriction.</summary>
        public static void ApplyFriction(ref MoveState s, SourceMovementConfig cfg, float dt)
        {
            float speed = s.Velocity.magnitude;
            if (speed < 0.1f) return;

            float control = Mathf.Max(speed, cfg.StopSpeed);
            float drop = control * cfg.Friction * dt * s.SurfaceFriction;
            float newSpeed = Mathf.Max(0f, speed - drop);

            s.Velocity *= newSpeed / speed;
        }

        /// <summary>Source ClipVelocity, overbounce = 1.0.</summary>
        public static Vector3 ClipVelocity(Vector3 v, Vector3 normal, float overbounce = 1f)
        {
            float backoff = Vector3.Dot(v, normal) * overbounce;
            Vector3 outVel = v - normal * backoff;

            // Source'un yuvarlama duzeltmesi: sonuc hala duzleme dogru bakiyorsa temizle.
            float adjust = Vector3.Dot(outVel, normal);
            if (adjust < 0f) outVel -= normal * adjust;

            return outVel;
        }

        static void ComputeWish(MoveInput input, MoveState s, SourceMovementConfig cfg,
                                out Vector3 wishDir, out float wishSpeed)
        {
            float maxWish = Mathf.Min(cfg.RunSpeed, cfg.MaxSpeed);
            if (s.Ducking) maxWish *= cfg.DuckSpeedMultiplier;

            Vector3 wishVel = input.ForwardDir * (input.Forward * maxWish)
                            + input.RightDir * (input.Side * maxWish);
            wishVel.y = 0f;

            wishSpeed = wishVel.magnitude;
            if (wishSpeed > maxWish && wishSpeed > 0f)
            {
                wishVel *= maxWish / wishSpeed;      // capraz basinca hizlanma yok
                wishSpeed = maxWish;
            }

            wishDir = wishSpeed > 0.0001f ? wishVel / wishSpeed : Vector3.zero;
        }

        static void ClampVelocity(ref MoveState s, SourceMovementConfig cfg)
        {
            float m = cfg.MaxVelocity;
            s.Velocity.x = Mathf.Clamp(s.Velocity.x, -m, m);
            s.Velocity.y = Mathf.Clamp(s.Velocity.y, -m, m);
            s.Velocity.z = Mathf.Clamp(s.Velocity.z, -m, m);
        }

        // ---------------------------------------------------------------- merdiven

        /// <summary>
        /// Source LadderMove. Merdivendeyken yercekimi, friction ve hava ivmesi YOK;
        /// hiz dogrudan bakis yonunden uretilir ve merdiven duzlemine izdusurulur.
        /// Space merdivenden iter ve normal havada hareketle devam edilir.
        /// true donerse tick merdivenle tamamlanmistir.
        /// </summary>
        static bool HandleLadder(ref MoveState s, MoveInput input, SourceMovementConfig cfg,
                                 IHullCaster caster, ILadderProbe ladders, Vector3 half, float dt)
        {
            s.OnLadder = false;
            if (!cfg.EnableLadders || ladders == null) return false;

            Vector3 normal;
            if (!ladders.TryGetLadder(s.Position, half, out normal)) return false;

            // Cok hizli gecen bir kosuyu merdiven yakalayip oldurmesin (opsiyonel).
            if (cfg.LadderMaxGrabSpeed > 0f && s.HorizontalSpeed > cfg.LadderMaxGrabSpeed)
                return false;

            s.LadderNormal = normal;

            // Space → merdivenden itip ayril, tick'in geri kalani normal havada hareket.
            bool jumpPressed = cfg.AutoHop ? input.JumpHeld : (input.JumpHeld && !s.JumpWasHeld);
            if (jumpPressed)
            {
                s.Velocity = normal * cfg.LadderPushOffSpeed;
                s.JumpWasHeld = input.JumpHeld;
                s.Grounded = false;
                return false;
            }
            s.JumpWasHeld = input.JumpHeld;
            s.OnLadder = true;
            s.Grounded = false;
            s.SurfaceFriction = 1f;

            s.Velocity = LadderVelocity(input, cfg, normal);

            int bumps;
            TryPlayerMove(ref s.Position, ref s.Velocity, half, cfg, caster, dt, out bumps);
            s.LastBumpCount = bumps;

            // Zemin durumunu guncel tut — merdivenin dibine inince yurumeye devam edilebilsin.
            bool wasOnLadder = s.OnLadder;
            CategorizePosition(ref s, cfg, caster, half);
            s.OnLadder = wasOnLadder;

            return true;
        }

        /// <summary>
        /// Source SDK LadderMove'un hiz hesabi (HL2 merdiveni).
        ///
        /// Kritik kisim: hizin merdiven YUZUNE DOGRU olan bileseni atilmaz — merdiven
        /// duzleminde DIKEY harekete cevrilir. Bu yuzden merdivene duz bakip W'ye basmak
        /// yukari tirmandirir; yukari bakmak sart degildir. S basmak asagi indirir.
        /// </summary>
        public static Vector3 LadderVelocity(MoveInput input, SourceMovementConfig cfg, Vector3 ladderNormal)
        {
            if (Mathf.Approximately(input.Forward, 0f) && Mathf.Approximately(input.Side, 0f))
                return Vector3.zero;      // merdivende girdisiz asili kalinir

            Vector3 forward = Quaternion.Euler(input.Pitch, input.Yaw, 0f) * Vector3.forward;
            Vector3 right = Quaternion.Euler(0f, input.Yaw, 0f) * Vector3.right;

            Vector3 velocity = forward * (input.Forward * cfg.LadderClimbSpeed)
                             + right * (input.Side * cfg.LadderClimbSpeed);

            // Merdiven duzleminde yatay eksen.
            Vector3 perp = Vector3.Cross(Vector3.up, ladderNormal);
            if (perp.sqrMagnitude < 1e-6f) return Vector3.zero;
            perp.Normalize();

            // Yuze dik bilesen (merdivene bastiriyorsak negatif).
            float intoFace = Vector3.Dot(velocity, ladderNormal);

            // Duzlem ici bilesen.
            Vector3 lateral = velocity - ladderNormal * intoFace;

            // Merdiven boyunca "yukari" ekseni.
            Vector3 alongLadder = Vector3.Cross(ladderNormal, perp);

            // Yuze bastirma miktarini dikey harekete cevir.
            Vector3 result = lateral - alongLadder * intoFace;

            float speed = result.magnitude;
            if (speed > cfg.LadderClimbSpeed) result *= cfg.LadderClimbSpeed / speed;

            return result;
        }

        // ---------------------------------------------------------------- comelme

        /// <summary>
        /// Anlik comelme/kalkma. Source'un 0.4 sn'lik gecis animasyonu yok — bhop
        /// sunucularindaki +duck davranisina bu daha yakin.
        /// Havada comelince ayaklar yukari kalkar (duck-jump), kalkinca geri iner.
        /// </summary>
        static void HandleDuck(ref MoveState s, MoveInput input, SourceMovementConfig cfg, IHullCaster caster)
        {
            if (input.DuckHeld == s.Ducking) return;

            float heightDelta = cfg.StandingHullSize.y - cfg.DuckedHullSize.y;

            if (input.DuckHeld)
            {
                if (!s.Grounded) s.Position += Vector3.up * heightDelta;
                s.Ducking = true;
            }
            else
            {
                Vector3 target = s.Grounded ? s.Position : s.Position - Vector3.up * heightDelta;
                if (!caster.HullOverlaps(target, cfg.StandingHalfExtents))
                {
                    s.Position = target;
                    s.Ducking = false;
                }
                // Tavan varsa comelik kal.
            }
        }

        // ---------------------------------------------------------------- zemin

        static void CategorizePosition(ref MoveState s, SourceMovementConfig cfg,
                                       IHullCaster caster, Vector3 half)
        {
            // Yukari dogru hizliysak (ziplama ani) zemin arama.
            if (s.Velocity.y > cfg.NonJumpVelocity)
            {
                s.Grounded = false;
                s.GroundNormal = Vector3.up;
                s.SurfaceFriction = cfg.AirSurfaceFriction;
                return;
            }

            Vector3 endFeet, normal;
            float frac;
            bool hit = caster.SweepHull(s.Position, half, Vector3.down * 2f, out endFeet, out normal, out frac);

            if (!hit || normal.y < cfg.GroundNormalThreshold)
            {
                // Zemin yok VEYA yurunemeyecek kadar dik => surf rampasi => havada sayilir.
                s.Grounded = false;
                s.GroundNormal = hit ? normal : Vector3.up;
                s.SurfaceFriction = s.Velocity.y > 0f ? cfg.AirSurfaceFriction : 1f;
            }
            else
            {
                s.Grounded = true;
                s.GroundNormal = normal;
                s.SurfaceFriction = 1f;
            }
        }

        /// <summary>Source StayOnGround — egimde/basamakta zeminden kopmamak icin asagi otur.</summary>
        static void StayOnGround(ref MoveState s, SourceMovementConfig cfg, IHullCaster caster, Vector3 half)
        {
            Vector3 up, upNormal;
            float upFrac;
            caster.SweepHull(s.Position, half, Vector3.up * 2f, out up, out upNormal, out upFrac);

            Vector3 endFeet, normal;
            float frac;
            bool hit = caster.SweepHull(up, half, Vector3.down * (cfg.StepHeight + 2f),
                                        out endFeet, out normal, out frac);

            if (hit && frac > 0f && frac < 1f && normal.y >= cfg.GroundNormalThreshold)
            {
                if (Mathf.Abs(s.Position.y - endFeet.y) > 0.5f)
                    s.Position = endFeet;
            }
        }

        // ---------------------------------------------------------------- hareket

        static void WalkMove(ref MoveState s, SourceMovementConfig cfg, IHullCaster caster,
                             Vector3 half, float dt, out int bumps)
        {
            s.Velocity.y = 0f;
            bumps = 0;

            // Once dogrudan hedefe gitmeyi dene.
            Vector3 endFeet, normal;
            float frac;
            bool hit = caster.SweepHull(s.Position, half, s.Velocity * dt, out endFeet, out normal, out frac);
            if (!hit)
            {
                s.Position = endFeet;
                StayOnGround(ref s, cfg, caster, half);
                return;
            }

            StepMove(ref s, cfg, caster, half, dt, out bumps);
            StayOnGround(ref s, cfg, caster, half);
        }

        /// <summary>
        /// Source StepMove: ayni hareketi hem duz hem 18 unit yukaridan dener,
        /// yatayda daha uzaga gideni secer. 18'lik basamaga cikip 19'a cikamamanin sebebi bu.
        /// </summary>
        static void StepMove(ref MoveState s, SourceMovementConfig cfg, IHullCaster caster,
                             Vector3 half, float dt, out int bumps)
        {
            Vector3 startPos = s.Position;
            Vector3 startVel = s.Velocity;

            // 1) Duz kaydirma.
            TryPlayerMove(ref s.Position, ref s.Velocity, half, cfg, caster, dt, out bumps);
            Vector3 downPos = s.Position;
            Vector3 downVel = s.Velocity;

            // 2) Bastan basla, bir basamak yukari cik.
            s.Position = startPos;
            s.Velocity = startVel;

            Vector3 stepped, n;
            float f;
            caster.SweepHull(s.Position, half, Vector3.up * (cfg.StepHeight + DistEpsilon), out stepped, out n, out f);
            s.Position = stepped;

            int upBumps;
            TryPlayerMove(ref s.Position, ref s.Velocity, half, cfg, caster, dt, out upBumps);
            bumps += upBumps;

            // 3) Basamaktan asagi in.
            Vector3 landed, landNormal;
            float landFrac;
            bool landed_ok = caster.SweepHull(s.Position, half, Vector3.down * (cfg.StepHeight + DistEpsilon),
                                              out landed, out landNormal, out landFrac);

            if (!landed_ok || landNormal.y < cfg.GroundNormalThreshold)
            {
                // Basamak ustunde saglam zemin yok — duz denemenin sonucunu kullan.
                s.Position = downPos;
                s.Velocity = downVel;
                return;
            }

            s.Position = landed;
            Vector3 upPos = s.Position;

            float downDist = Sqr(downPos.x - startPos.x) + Sqr(downPos.z - startPos.z);
            float upDist = Sqr(upPos.x - startPos.x) + Sqr(upPos.z - startPos.z);

            if (downDist > upDist)
            {
                s.Position = downPos;
                s.Velocity = downVel;
            }
            else
            {
                s.Velocity.y = downVel.y;
            }
        }

        /// <summary>
        /// Source TryPlayerMove — collide &amp; slide, en fazla MaxBumps iterasyon.
        /// Iki duzlem birden carpilirsa (crease) iki normalin cross'u yonunde kayar.
        /// </summary>
        public static void TryPlayerMove(ref Vector3 pos, ref Vector3 vel, Vector3 half,
                                         SourceMovementConfig cfg, IHullCaster caster, float dt,
                                         out int bumps)
        {
            Vector3 primalVelocity = vel;
            Vector3 originalVelocity = vel;
            Vector3 newVelocity = Vector3.zero;

            float timeLeft = dt;
            int numPlanes = 0;
            int maxBumps = Mathf.Max(1, cfg.MaxBumps);

            for (bumps = 0; bumps < maxBumps; bumps++)
            {
                if (vel.sqrMagnitude < 1e-8f) break;

                Vector3 endFeet, normal;
                float frac;
                bool hit = caster.SweepHull(pos, half, vel * timeLeft, out endFeet, out normal, out frac);
                pos = endFeet;

                if (!hit) break;                        // yol acik, hepsini gittik

                timeLeft -= timeLeft * frac;

                if (numPlanes >= s_Planes.Length)
                {
                    vel = Vector3.zero;
                    break;
                }
                s_Planes[numPlanes++] = normal;

                if (numPlanes == 1)
                {
                    newVelocity = ClipVelocity(originalVelocity, s_Planes[0]);
                    vel = newVelocity;
                    originalVelocity = newVelocity;
                }
                else
                {
                    int i, j = 0;
                    for (i = 0; i < numPlanes; i++)
                    {
                        newVelocity = ClipVelocity(originalVelocity, s_Planes[i]);
                        for (j = 0; j < numPlanes; j++)
                        {
                            if (j == i) continue;
                            if (Vector3.Dot(newVelocity, s_Planes[j]) < 0f) break;
                        }
                        if (j == numPlanes) break;      // bu duzlem tum digerlerini de saglıyor
                    }

                    if (i != numPlanes)
                    {
                        vel = newVelocity;
                    }
                    else
                    {
                        // Crease: iki duzlem arasindaki kanalda, kesisim cizgisi boyunca kay.
                        if (numPlanes != 2)
                        {
                            vel = Vector3.zero;
                            break;
                        }
                        Vector3 dir = Vector3.Cross(s_Planes[0], s_Planes[1]);
                        if (dir.sqrMagnitude < 1e-8f) { vel = Vector3.zero; break; }
                        dir.Normalize();
                        vel = dir * Vector3.Dot(dir, vel);
                    }

                    // Geri sekmeyi engelle.
                    if (Vector3.Dot(vel, primalVelocity) <= 0f)
                    {
                        vel = Vector3.zero;
                        break;
                    }
                }
            }
        }

        static float Sqr(float v) { return v * v; }
    }
}
