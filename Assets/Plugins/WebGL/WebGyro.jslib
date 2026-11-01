// The browser version's gyro aim (GyroAim.cs), where Unity's gyroscope does not work. Each 'deviceorientation' event
// gives the phone's attitude as the W3C angles alpha, beta and gamma, which iPhones and Android phones report alike
// (their 'devicemotion' events differ: iOS turns accelerationIncludingGravity around). The turn from one event to the
// next is split into a turn about the world's vertical (yaw, degrees, positive to the LEFT: anticlockwise seen from
// above) and a tip about the screen's level axis (pitch, degrees, positive when the phone's back points higher),
// whichever way the phone is held. They add up here until the game takes them, once a frame. An iPhone or iPad
// (iOS 13 and later) sends no events until the player allows them, and a page may only ask during a touch: after
// gyro aim is switched on, the next touch asks. The browser keeps the answer for the site until its app quits, so after
// a no, asking again (even after a reload) gets no at once, without a question.
mergeInto(LibraryManager.library, {
  // Starts listening (gyro aim switched on). The state, for WebGyroState: 0 off, 1 waiting for a touch to ask,
  // 2 asking, 3 listening (nothing yet), 4 working, 5 not allowed, 6 no motion data.
  WebGyroStart: function () {
    var g = Module.webGyro;
    if (!g) {
      g = Module.webGyro = { on: false, state: 0, allowed: false, yaw: 0, pitch: 0, last: null, lastTime: 0, since: 0 };

      g.onOrientation = function (e) {
        if (!g.on || e.alpha == null || e.beta == null || e.gamma == null) return;
        var r = Math.PI / 180;
        var cA = Math.cos(e.alpha * r), sA = Math.sin(e.alpha * r);
        var cB = Math.cos(e.beta * r), sB = Math.sin(e.beta * r);
        var cG = Math.cos(e.gamma * r), sG = Math.sin(e.gamma * r);
        // The attitude as a rotation matrix, Rz(alpha) Rx(beta) Ry(gamma) as in the W3C spec, by rows. The earth's
        // axes: x east, y north, z up; its columns are the phone's axes (x to the screen's right, y to its top, z out
        // of it) in the earth's. A matrix has no jumps where the angles have them (as the phone passes upright).
        var m = [cA * cG - sA * sB * sG, -cB * sA, cG * sA * sB + cA * sG,
                 cG * sA + cA * sB * sG, cA * cB, sA * sG - cA * cG * sB,
                 -cB * sG, sB, cB * cG];
        var now = performance.now(), p = g.last, gap = now - g.lastTime;
        g.last = m;
        g.lastTime = now;
        g.state = 4;
        g.allowed = true;
        if (!p || gap > 250) return;   // the first one, or after a break (a hidden tab): where the phone is now, no turn

        // The turn from the last attitude to this one, in the earth's axes: D = M P' (D[i][j] = row i of M . row j of P).
        function d(i, j) { return m[3 * i] * p[3 * j] + m[3 * i + 1] * p[3 * j + 1] + m[3 * i + 2] * p[3 * j + 2]; }
        // Its axis times the sine of its angle (right-hand rule: positive is anticlockwise seen from the axis's tip)...
        var vx = (d(2, 1) - d(1, 2)) / 2, vy = (d(0, 2) - d(2, 0)) / 2, vz = (d(1, 0) - d(0, 1)) / 2;
        // ...and so times the angle itself, in degrees.
        var sine = Math.sqrt(vx * vx + vy * vy + vz * vz), cosine = (d(0, 0) + d(1, 1) + d(2, 2) - 1) / 2;
        var k = (sine > 1e-9 ? Math.atan2(sine, cosine) / sine : 1) / r;
        if (!isFinite(k)) return;

        // About the vertical (the earth's z): anticlockwise seen from above is a turn to the left.
        g.yaw += vz * k;
        // The screen's level axis, to its right: up crossed with the phone's z axis (M's last column) = (-zy, zx, 0).
        // About it, anticlockwise brings the top edge closer, so the back points higher. A phone lying (almost) flat
        // has no such axis: its tipping is left alone.
        var zx = m[2], zy = m[5], level = Math.sqrt(zx * zx + zy * zy);
        if (level > 0.2) g.pitch += (vy * zx - vx * zy) / level * k;
      };

      // iPhones and iPads ask the player, and only during a touch (a touch's end, or a click).
      g.ask = function () {
        document.removeEventListener("touchend", g.ask, true);
        document.removeEventListener("click", g.ask, true);
        if (!g.on || g.state !== 1) return;   // switched off, or the events came anyway (allowed before)
        g.state = 2;
        var answer;
        try {
          answer = window.DeviceOrientationEvent["requestPermission"]();
        } catch (e) {
          g.state = 5;
          return;
        }
        Promise.resolve(answer).then(function (result) {
          if (result === "granted") {
            g.allowed = true;
            if (g.on) {
              window.addEventListener("deviceorientation", g.onOrientation, true);
              if (g.state === 2) { g.state = 3; g.since = performance.now(); }
            }
          } else if (g.state === 2) g.state = 5;
        }, function () {
          // Not counted as a touch: ask again at the next one.
          if (g.on && g.state === 2) g.listenForTouch();
        });
      };

      g.listenForTouch = function () {
        g.state = 1;
        document.addEventListener("touchend", g.ask, true);
        document.addEventListener("click", g.ask, true);
      };
    }
    if (g.on) return;
    g.on = true;
    g.yaw = g.pitch = 0;
    g.last = null;
    g.since = performance.now();
    if (!window.DeviceOrientationEvent) {
      g.state = 6;
      return;
    }
    window.addEventListener("deviceorientation", g.onOrientation, true);
    if (!g.allowed && typeof window.DeviceOrientationEvent["requestPermission"] === "function") g.listenForTouch();
    else g.state = 3;
  },

  WebGyroStop: function () {
    var g = Module.webGyro;
    if (!g || !g.on) return;
    g.on = false;
    g.state = 0;
    g.yaw = g.pitch = 0;
    window.removeEventListener("deviceorientation", g.onOrientation, true);
    document.removeEventListener("touchend", g.ask, true);
    document.removeEventListener("click", g.ask, true);
  },

  // Listening for a few seconds with nothing come: this browser or device gives no motion data.
  WebGyroState: function () {
    var g = Module.webGyro;
    if (!g || !g.on) return 0;
    if (g.state === 3 && performance.now() - g.since > 3000) return 6;
    return g.state;
  },

  // The turn since the last take, in degrees (positive to the left), and from now on none.
  WebGyroTakeYaw: function () {
    var g = Module.webGyro;
    if (!g) return 0;
    var yaw = g.yaw;
    g.yaw = 0;
    return yaw;
  },

  // The tip since the last take, in degrees (positive with the back pointing higher), and from now on none.
  WebGyroTakePitch: function () {
    var g = Module.webGyro;
    if (!g) return 0;
    var pitch = g.pitch;
    g.pitch = 0;
    return pitch;
  },
});
