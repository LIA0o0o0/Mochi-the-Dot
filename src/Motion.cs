using System;

namespace KittyCursor
{
    // All time is in seconds. Input deltas are measured in logical pixels,
    // independent of the cat's size or placement beside the pointer.
    internal sealed partial class Motion
    {
        const double Tau = 2 * Math.PI;
        const double Never = -1000;
        readonly Pose pose = new Pose();
        readonly ShakeAxis horizontal = new ShakeAxis();
        readonly ShakeAxis vertical = new ShakeAxis();
        readonly Circles circles = new Circles();
        readonly Swat leftPaw = new Swat(), rightPaw = new Swat();
        bool wasLeft, wasRight, dragging, sleeping, circled;
        double dragX, dragY, idle, leftTime, rightTime;
        bool crossed, orbitEnabled=true;
        double shaken = Never;
        double rollTarget, spinSpeed, curlPhase;
        bool stoppingRoll;
        double meowed = Never, lastVolume = Never;
        double nextBlink = 2.7;
        double steerX, steerY, steerUntil, targetHeading, angularSpeed;

        internal Pose Pose { get { return pose; } }
        internal string Sound { get; private set; }

        // Time-based exponential response keeps the same feel across timer rates.
        static double Ease(double from, double to, double rate, double dt)
        {
            double diff = (from - to) * Math.Exp(-rate * dt);
            return Math.Abs(diff) < 0.001 ? to : to + diff;
        }

        static double Smooth(double t)
        {
            if (t <= 0) return 0;
            if (t >= 1) return 1;
            return t * t * (3 - 2 * t);
        }

        sealed class Swat
        {
            const double Windup = .110, Contact = .157;
            double start = Never, retractAt, fromLift, fromReach;
            bool queued, sounded = true;

            internal bool Step(double now, bool tapped, bool down, bool cancel, bool dragging,
                               ref double lift, ref double reach)
            {
                if (cancel)
                {
                    start = Never;
                    queued = false;
                    sounded = true;
                    lift = reach = 0;
                    return false;
                }
                if (dragging && down)
                {
                    // Skip any remaining wind-up once a drag is confirmed.
                    // A grip is continuous contact, not another tap.
                    start = now - Contact;
                    retractAt = now;
                    queued = false;
                    sounded = true;
                    lift = 0;
                    reach = 1;
                    return false;
                }
                double age = now - start;
                bool contact = !sounded && age >= Contact;
                sounded |= contact;
                // Finish the current slap before a rapid double click winds
                // up again. A burst never leaves a long queue of stale taps.
                queued |= tapped;
                if (queued && age >= .205 && !contact)
                {
                    start = now;
                    retractAt = now + .232;
                    age = 0;
                    queued = sounded = false;
                    fromLift = lift;
                    fromReach = reach;
                }
                if (start == Never)
                {
                    lift = reach = 0;
                    return false;
                }
                if (down) retractAt = Math.Max(retractAt, now);
                double raise = Smooth((age + .012) / .11);
                double snap = Smooth((age - Windup) / (Contact - Windup));
                double retract = Smooth((now - retractAt) / .16);
                lift = (fromLift + (1 - fromLift) * raise) * (1 - snap);
                reach = fromReach * (1 - raise) + snap * (1 - retract);
                return contact;
            }
        }

        void Anticipate(Options options)
        {
            // A tentative reach never starts the strike or resets the sleep clock.
            if (!options.Feint || idle < 1.60 || sleeping) return;
            int cycle = (int)((idle - 1.60) / 3.55);
            double start = 1.60 + cycle * 3.55;
            if (options.Sleeping && start + 1 > options.SleepSeconds) return;
            double t = idle - start;
            double lift = .64 * Smooth(t / .33) * (1 - Smooth((t - .61) / .39));
            // When side-on, lead with the paw nearest the camera.
            bool firstLeft = Math.Sin(pose.Yaw) <= .15;
            if ((cycle % 2 == 0) == firstLeft) pose.LiftLeft = lift;
            else pose.LiftRight = lift;
        }

        bool Roll(double dt, int direction, bool pressed, bool enabled)
        {
            if (!enabled)
            {
                pose.Roll = pose.Curl = rollTarget = spinSpeed = curlPhase = 0;
                pose.RollDirection = 0;
                stoppingRoll = false;
                return false;
            }
            if (pressed && curlPhase > 0)
            {
                // Land upright before the paw makes contact.
                stoppingRoll = true;
                rollTarget = Math.Round(pose.Roll / Tau) * Tau;
            }
            else if (!pressed && direction != 0)
            {
                if (curlPhase == 0 && Sound == null) Sound = "roll";
                stoppingRoll = false;
                pose.RollDirection = direction;
                int sign = Math.Sign(direction);
                rollTarget = sign * Tau * (1 + Math.Floor(sign * pose.Roll / Tau + .45));
            }

            double remaining = rollTarget - pose.Roll;
            if (remaining == 0)
            {
                pose.Roll = rollTarget = spinSpeed = 0;
                curlPhase = Math.Max(0, curlPhase - dt / (stoppingRoll ? .055 : .15));
            }
            else
            {
                // Tuck the feet and tail before rotating. Use only the portion
                // of this frame left over after the tuck for the first turn.
                double spinDt = Math.Max(0, dt - (1 - curlPhase) * .11);
                curlPhase = Math.Min(1, curlPhase + dt / .11);
                int sign = Math.Sign(remaining);
                spinSpeed = stoppingRoll ? sign * 38 : Ease(spinSpeed, sign * 21.5, 44, spinDt);
                double step = spinSpeed * spinDt;
                if (!stoppingRoll) step *= Math.Min(1, Math.Sqrt(Math.Abs(remaining) / 1.9));
                if (step * sign >= Math.Abs(remaining)) pose.Roll = rollTarget = spinSpeed = 0;
                else pose.Roll += step;
            }
            pose.Curl = Smooth(curlPhase);
            return curlPhase > 0;
        }

        void Turn(double dt, double dx, double dy)
        {
            // Measure net travel, not individual reports. A slow deliberate move
            // adds up, but tiny reversals and occasional drift don't steer the cat.
            if (dx != 0 || dy != 0)
            {
                if (pose.Time >= steerUntil)
                {
                    steerX = steerY = 0;
                    steerUntil = pose.Time + 0.38;
                }
                steerX += dx;
                steerY += dy;
                if (steerX * steerX + steerY * steerY >= 3.5 * 3.5)
                {
                    double direction = Math.Atan2(steerX, -steerY);
                    // Keep the displayed angle continuous when passing through +/- pi.
                    double arc = Math.IEEERemainder(direction - pose.Heading, Tau);
                    if (Math.Abs(arc) == Math.PI && arc * angularSpeed < 0) arc = -arc;
                    targetHeading = pose.Heading + arc;
                    steerUntil = 0;
                }
            }

            double error = targetHeading - pose.Heading;
            if (Math.Abs(error) < .0005)
            {
                pose.Heading = targetHeading;
                angularSpeed = 0;
                return;
            }

            // Exact critically damped response for this interval. Give a U-turn
            // more time than a slight correction and avoid overshoot on retarget.
            double rate = 28 - 4 * Math.Abs(error);
            if (angularSpeed * error < 0) angularSpeed = 0;
            else if (Math.Abs(angularSpeed) > rate * Math.Abs(error)) angularSpeed = rate * error;
            double slope = angularSpeed - rate * error;
            double decay = Math.Exp(-rate * dt);
            pose.Heading = targetHeading + (slope * dt - error) * decay;
            angularSpeed = (angularSpeed - rate * slope * dt) * decay;
        }

        internal void Step(double dt, double dx, double dy, bool left, bool right,
                           bool middle, int wheel, bool volume, bool busy, Options options,
                           int horizontalWheel = 0, int boundary = 0)
        {
            Sound = null;
            dt = Math.Max(0, dt);
            double now = pose.Time += dt;
            Turn(dt, dx, dy);
            double distance = Math.Sqrt(dx * dx + dy * dy);
            // Track the two paws independently, including overlapping buttons.
            bool leftDown = left || middle, rightDown = right || middle;
            bool pressed = leftDown || rightDown;
            int direction = wheel != 0 ? Math.Sign(wheel) : 2 * Math.Sign(horizontalWheel);
            bool loading = busy && options.Loading;
            idle = (distance > 0 || pressed || direction != 0 || volume || loading) ? 0 : idle + dt;

            // Latch a drag only after the pointer exits the click's dead zone.
            // Never count travel from before the press, or jitter while holding.
            bool held = (leftDown && wasLeft) || (rightDown && wasRight);
            if (!held)
            {
                dragX = dragY = 0;
                crossed = false;
            }
            else
            {
                dragX += dx;
                dragY += dy;
                crossed |= dragX * dragX + dragY * dragY >= 16;
            }
            dragging = crossed && options.Dragging;
            pose.Dragging = dragging;
            pose.Drag = options.Dragging ? Ease(pose.Drag, dragging ? 1 : 0, 28, dt) : 0;
            leftTime = leftDown ? leftTime + dt : 0;
            rightTime = rightDown ? rightTime + dt : 0;
            bool cancel = (crossed && !options.Dragging) || (options.Rolling && direction != 0 && !pressed);
            bool burst = RapidInput(now, (left && !wasLeft) || (right && !wasRight),
                                    pressed, !options.RapidTaps || cancel || dragging || middle || (left && right));
            cancel |= burst;
            // A disabled single tap must not suppress long presses, drags
            // or rapid alternation. A disabled hold still allows a short hit.
            bool pinLeft = dragging || (options.Holding && (rapidHold || (!options.Swat && leftTime >= .17)));
            bool pinRight = dragging || (options.Holding && (rapidHold || (!options.Swat && rightTime >= .17)));
            double priorLeft=pose.LeftPaw, priorRight=pose.RightPaw;
            bool hitLeft = leftPaw.Step(now, options.Swat && leftDown && !wasLeft,
                                        leftDown && (options.Holding || dragging), cancel || (!options.Swat && !pinLeft),
                                        pinLeft, ref pose.LiftLeft, ref pose.LeftPaw);
            bool hitRight = rightPaw.Step(now, options.Swat && rightDown && !wasRight,
                                          rightDown && (options.Holding || dragging), cancel || (!options.Swat && !pinRight),
                                          pinRight, ref pose.LiftRight, ref pose.RightPaw);
            // Without a tap animation, ease into a sustained grip and release
            // instead of snapping the paw from rest to the dot in one frame.
            if (!options.Swat && options.Holding && !dragging && !cancel)
            {
                pose.LeftPaw=Ease(priorLeft, pinLeft && leftDown ? 1 : 0, 34, dt);
                pose.RightPaw=Ease(priorRight, pinRight && rightDown ? 1 : 0, 34, dt);
            }
            if (hitLeft || hitRight) Sound = "tap";
            if (burst) Alternate(now);
            wasLeft = leftDown;
            wasRight = rightDown;

            if (!options.Meowing) meowed = Never;
            if (volume)
            {
                // A held volume key may emit many repeat events.
                if (options.Meowing && now - lastVolume > 0.35 && now - meowed > 1.15)
                {
                    meowed = now;
                    Sound = "meow";
                }
                lastVolume = now;
            }
            double voiceAge = now - meowed;
            pose.Meow = Smooth((voiceAge + 0.03) / 0.10) * (1 - Smooth((voiceAge - 0.28) / 0.24));

            bool rolling = Roll(dt, direction, pressed, options.Rolling);

            // A deliberate click, scroll or volume change interrupts the stumble.
            bool interrupt = (!options.Shaking && !options.Circling) || pressed || rolling || direction != 0 || volume;
            if (interrupt || (circled ? !options.Circling : !options.Shaking)) shaken = Never;
            if (orbitEnabled != options.Circling)
            {
                circles.Reset();
                orbitEnabled = options.Circling;
            }
            if (!options.Shaking) { horizontal.Reset(); vertical.Reset(); }
            if (interrupt || now - shaken < (circled ? 2.1 : 1.9) || dt > 0.22 || distance > 400)
            {
                horizontal.Reset();
                vertical.Reset();
                circles.Reset();
            }
            else
            {
                // Keep sampling direction to distinguish a sideways shake
                // from an orbit, even if the latter animation is disabled.
                bool orbit = circles.Step(now, dt, dx, dy, distance) && options.Circling;
                bool shake = options.Shaking && (horizontal.Reversed(now, dx) | vertical.Reversed(now, dy));
                if (shake && !circles.Linear)
                {
                    // A fast circle has repeated reversals on both axes.
                    horizontal.Reset();
                    vertical.Reset();
                    shake = false;
                }
                if (orbit || shake)
                {
                    circled = orbit;
                    shaken = now;
                    Sound = "dizzy";
                }
            }
            double age = now - shaken;
            double fade = circled ? (age - 1.7) / .4 : (age - .85) / .46;
            pose.Dizzy = Smooth((age + .035) / .12) * (1 - Smooth(fade));
            pose.Fall = circled ? 0 : Smooth((age - .48) / .32) * (1 - Smooth((age - 1.26) / .38));

            bool settled = age > (circled ? 2.1 : 1.64);
            bool sleep = options.Sleeping && idle >= Math.Max(1, options.SleepSeconds) && settled;
            if (sleep && !sleeping) Sound = "purr";
            sleeping = sleep;
            pose.Sleep = Ease(pose.Sleep, sleeping ? 1 : 0, sleeping ? 5 : 30, dt);
            pose.Busy = Ease(pose.Busy, loading && !pressed && !rolling ? 1 : 0, 12, dt);
            if (!loading && !rolling && settled && pose.Groom==0) Anticipate(options);
            if (now > nextBlink + 0.16) nextBlink = now + 3.4 + 1.3 * Math.Sin(now * 1.73);
            pose.Blink = Smooth((now - nextBlink) / 0.063) * (1 - Smooth((now - nextBlink - 0.073) / 0.087));

            Activities(dt, dx, dy, distance, pressed || rolling || direction != 0 || volume || loading || !settled || burst, boundary, options);
            bool moving = distance > 0 && !rolling && age > 1.52;
            double speed = distance / Math.Max(dt, 0.001);
            double walk = moving ? 0.2 + 0.8 * Math.Min(1, Math.Sqrt(speed / 920)) : 0;
            pose.Walk = Ease(pose.Walk, walk, moving ? 35 : 15, dt);
            if (pose.Walk > 0)
                pose.Stride = (pose.Stride + dt * Tau * (0.65 + 3.75 * pose.Walk)) % Tau;
            pose.Face = Ease(pose.Face, moving ? dx / distance : 0, moving ? 22 : 4, dt);
            pose.LookY = Ease(pose.LookY, moving ? dy / distance : 0, moving ? 21 : 5, dt);
        }

        // Scan back from the moving tip so that an arbitrary approach stroke
        // doesn't become part of the first lap. Only recent relative positions
        // are needed, and a completed lap can never be counted twice.
        sealed class Circles
        {
            struct Sample { internal double X, Y, Time, Step; }
            readonly Sample[] history = new Sample[512];
            int count, next, laps;
            double last = Never, completed, lastX, lastY, lastLength;
            double xx, xy, yy;

            // The determinant of the recent direction tensor is near zero
            // for a straight shake at any angle, even a diagonal one.
            internal bool Linear
            {
                get { return xx * yy - xy * xy <= .055 * (xx + yy) * (xx + yy); }
            }

            void Add(double x, double y, double time, double step)
            {
                history[next] = new Sample { X=x, Y=y, Time=time, Step=step };
                next = (next + 1) % history.Length;
                count = Math.Min(count + 1, history.Length);
            }

            internal void Reset()
            {
                last = Never;
                lastLength = xx = xy = yy = 0;
                count = laps = 0;
            }

            internal bool Step(double now, double dt, double dx, double dy, double distance)
            {
                if (distance == 0) return false;
                if (now - last > .32) Reset();
                if (now - completed > 2.5) laps = 0;
                double keep = Math.Exp(-5 * (now - last));
                xx = keep * xx + dx * dx / distance;
                xy = keep * xy + dx * dy / distance;
                yy = keep * yy + dy * dy / distance;
                // Exclude a straight approach across the circle from the first
                // lap. Keep short steps, which often align due to pixel rounding.
                if (distance > 3 && count >= 4 && xx * yy - xy * xy <= .0002 * (xx + yy) * (xx + yy))
                    count = 2;
                if (distance > 2 && lastLength > 2 &&
                    lastX * dx + lastY * dy < -.70 * distance * lastLength)
                    count = laps = 0;
                last = now;
                lastX = dx;
                lastY = dy;
                lastLength = distance;

                if (count == 0) Add(0, 0, now - dt, 0);
                Sample tip = history[(next + history.Length - 1) % history.Length];
                double endX = tip.X + dx, endY = tip.Y + dy;
                double minX = 0, minY = 0, maxX = 0, maxY = 0, length = 0, twiceArea = 0;
                double px = 0, py = 0, ax = 0, ay = 0, step = distance;
                bool behind = false;
                for (int i = 1; i <= count; ++i)
                {
                    Sample sample = history[(next + history.Length - i) % history.Length];
                    if (now - sample.Time > 2.5) break;
                    double x = endX - sample.X, y = endY - sample.Y;
                    twiceArea += px * y - py * x;
                    length += step;
                    step = sample.Step;
                    px = x;
                    py = y;
                    minX = Math.Min(minX, x);
                    maxX = Math.Max(maxX, x);
                    minY = Math.Min(minY, y);
                    maxY = Math.Max(maxY, y);

                    // The path must move behind, then cross the line normal
                    // to the tip's direction near its origin.
                    if (ax == 0 && ay == 0)
                    {
                        double chord = Math.Sqrt(x * x + y * y);
                        if (chord < 7) continue;
                        ax = x / chord;
                        ay = y / chord;
                    }
                    double projection = x * ax + y * ay;
                    if (projection < -3) behind = true;
                    if (!behind || projection < -.6) continue;
                    double w = maxX - minX, h = maxY - minY;
                    double major = Math.Max(w, h), minor = Math.Min(w, h);
                    double area = Math.Abs(twiceArea) * .5;
                    if (minor < 36 || minor < .43 * major || x*x + y*y > .09 * major * major ||
                        area < .48 * w * h || area > .96 * w * h ||
                        4 * Math.PI * area < .55 * length * length) continue;

                    int sign = Math.Sign(twiceArea);
                    laps = laps * sign > 0 && sample.Time - completed < .3 ? laps + sign : sign;
                    completed = now;
                    count = 0;
                    // Keep the fraction of this frame past the return crossing.
                    double extra = Math.Max(0, Math.Min(distance, projection));
                    if (extra > 0) Add(endX - dx * extra / distance, endY - dy * extra / distance,
                                       now - dt * extra / distance, 0);
                    distance = extra;
                    break;
                }
                Add(endX, endY, now, distance);
                return Math.Abs(laps) == 3;
            }
        }

        // Count quick alternating excursions, using the extreme of each leg
        // rather than single-frame direction changes from noisy mouse reports.
        sealed class ShakeAxis
        {
            int direction, legs;
            double deadline, position, extreme;

            internal void Reset()
            {
                direction = legs = 0;
                position = extreme = deadline = 0;
            }

            internal bool Reversed(double now, double delta)
            {
                if (now > deadline)
                {
                    Reset();
                    deadline = now + 0.20;
                }
                position += delta;
                if (direction * (position - extreme) > 0) extreme = position;
                if (Math.Abs(position - extreme) < 34) return false;
                direction = Math.Sign(position - extreme);
                extreme = position;
                deadline = now + 0.20;
                return ++legs >= 5;
            }
        }
    }
}