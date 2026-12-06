"""Platform-independent routing and asynchronous sequence playback."""

from collections import Counter
from dataclasses import dataclass
from math import ceil
from time import monotonic

from model import (COMMAND, DOWN, ESC, HOLD, NORMAL, SHIFT, TAP, TEXT, UP, WAIT, ShortcutKeys,
                   WHEEL_CODES, WHEEL_DELTA, WHEEL_DOWN, WHEEL_UP)


@dataclass
class Press:
    blocked: bool
    output: int = 0
    playback: "Playback | None" = None


@dataclass
class ProcessWait:
    process: object
    timeout: int | None


class Playback:
    def __init__(self, engine, key, binding, source):
        self.engine = engine
        self.key = key
        self.source = source
        self.script = engine.actions(binding)
        self.cancel_wait = None
        self.schedule(0)

    def schedule(self, milliseconds):
        timer = self.engine.schedule(milliseconds, self.advance)
        self.cancel_wait = lambda: self.engine.cancel(timer)

    def advance(self):
        self.cancel_wait = None
        try:
            wait = next(self.script)
            if isinstance(wait, ProcessWait):
                if self.engine.watch_job is not None:
                    self.cancel_wait = self.engine.watch_job(wait.process, wait.timeout, self.advance)
                if self.cancel_wait is None:
                    self.schedule(min(wait.timeout, 5) if wait.timeout is not None else 5)
            else:
                self.schedule(wait)
        except StopIteration:
            self.stop()
        except Exception as error:
            self.stop()
            self.engine.report(str(error))

    def stop(self):
        if self.cancel_wait is not None:
            self.cancel_wait()
            self.cancel_wait = None
        self.engine.playing.pop(self.key, None)
        self.script.close()


class Engine:
    def __init__(self, output, schedule, cancel, changed, report, watch_job=None, next_profile=None):
        self.output = output
        self.schedule = schedule
        self.cancel = cancel
        self.changed = changed
        self.report = report
        self.watch_job = watch_job
        self.next_profile = next_profile
        self.enabled = False
        self.bindings = {}
        self.pressed = {}
        self.shift = set()
        self.playing = {}
        self.held = Counter()
        self.wheel_remainders = {}
        self.capture = None
        self.shortcuts = ShortcutKeys()

    def set_shortcuts(self, shortcuts):
        self.shortcuts = shortcuts
        self.wheel_remainders.clear()

    def run_shortcut(self, code):
        if code == self.shortcuts.toggle:
            self.toggle()
        else:
            self.stop()

    def replace(self, bindings):
        self.stop(remaps=True)
        self.bindings = {(item.layer, item.trigger): item for item in bindings}

    def toggle(self):
        self.enabled = not self.enabled
        if not self.enabled:
            self.stop(remaps=True)
        self.changed()

    def begin_capture(self, allowed, complete):
        self.capture = (allowed, complete)

    def end_capture(self, complete):
        if self.capture is not None and self.capture[1] is complete:
            self.capture = None

    def capture_input(self, code):
        if self.capture is None:
            return False
        allowed, complete = self.capture
        if code == ESC or code in allowed:
            self.capture = None
            complete(None if code == ESC else code)
        return True

    def route(self, source, code, value, editing=False, mouse=False):
        """Return true when the original key event must not be forwarded."""
        physical = (source, code)
        if value == 0:
            return self.release(physical)
        if physical in self.pressed:
            press = self.pressed[physical]
            if value == 2 and press.output:
                self.output.repeat(press.output)
            return press.blocked
        if value != 1:
            return False
        if editing and self.capture is not None:
            self.pressed[physical] = Press(True)
            return self.capture_input(code)
        if self.shortcuts.contains(code):
            blocked = code != self.shortcuts.stop and not mouse
            self.pressed[physical] = Press(blocked)
            self.run_shortcut(code)
            return blocked
        binding = None if not self.enabled or editing else self.lookup(code)
        press = self.pressed[physical] = Press(binding is not None)
        if binding is None:
            return False

        if binding.behavior == "Shift":
            self.shift.add(physical)
            self.changed()
        elif binding.behavior == "Remap":
            try:
                self.change_output(binding.output, True)
                press.output = binding.output
            except OSError as error:
                press.blocked = False
                self.report(str(error))
                return False
        elif binding.behavior == "NextProfile":
            if self.next_profile is not None:
                self.next_profile()
        else:
            key = (binding.layer, binding.trigger)
            if key not in self.playing:
                playback = self.playing[key] = Playback(self, key, binding, source)
                if binding.while_held:
                    press.playback = playback
        return True

    def lookup(self, code):
        normal = self.bindings.get((NORMAL, code))
        if normal is not None and normal.behavior == "Shift":
            return normal
        return self.bindings.get((SHIFT, code)) if self.shift else normal

    def route_wheel(self, source, delta, editing=False):
        if not delta:
            return False
        code = WHEEL_UP if delta > 0 else WHEEL_DOWN
        if editing and self.capture_input(code):
            self.wheel_remainders.pop(source, None)
            return True
        if self.shortcuts.contains(code):
            previous, remainder = self.wheel_remainders.get(source, (None, 0))
            count, remainder = divmod(abs(delta) + (remainder if previous == code else 0), WHEEL_DELTA)
            if count:
                self.run_shortcut(code)
            self.wheel_remainders[source] = (code, remainder)
            return False
        binding = None if not self.enabled or editing else self.lookup(code)
        if binding is None or binding.behavior == "Shift":
            self.wheel_remainders.pop(source, None)
            return False
        previous, remainder = self.wheel_remainders.get(source, (None, 0))
        count, remainder = divmod(abs(delta) + (remainder if previous is binding else 0), WHEEL_DELTA)
        self.wheel_remainders[source] = (binding, remainder)
        if count:
            key = (binding.layer, binding.trigger)
            if binding.behavior == "Sequence":
                if key not in self.playing:
                    self.playing[key] = Playback(self, key, binding, source)
            elif binding.behavior == "NextProfile":
                if self.next_profile is not None:
                    self.next_profile()
            else:
                try:
                    self.tap_output(binding.output, count)
                except OSError as error:
                    self.report(str(error))
        return True

    def release(self, physical):
        press = self.pressed.pop(physical, None)
        if physical in self.shift:
            self.shift.remove(physical)
            self.changed()
        if press is None:
            return False
        if press.output:
            self.release_output(press.output)
        playback = press.playback
        if playback is not None and self.playing.get(playback.key) is playback:
            playback.stop()
        return press.blocked

    def track_passthrough(self, source, active):
        for code in active:
            self.pressed[(source, code)] = Press(False)

    def detach(self, source):
        self.wheel_remainders.pop(source, None)
        for playback in tuple(self.playing.values()):
            if playback.source == source:
                playback.stop()
        for physical in tuple(self.pressed):
            if physical[0] == source:
                self.release(physical)

    def stop(self, remaps=False):
        for playback in tuple(self.playing.values()):
            playback.stop()
        if remaps:
            self.shift.clear()
            self.wheel_remainders.clear()
            for press in self.pressed.values():
                if press.output:
                    self.release_output(press.output)
                    press.output = 0
            self.changed()

    def tap_output(self, code, count=1):
        if not self.held[code]:
            for _ in range(count):
                self.output.send(code, True)
                if code not in WHEEL_CODES:
                    self.output.send(code, False)

    def change_output(self, code, down):
        if code in WHEEL_CODES:
            if down:
                self.output.send(code, True)
            return
        count = self.held[code]
        if down:
            if count == 0:
                self.output.send(code, True)
            self.held[code] = count + 1
        elif count == 1:
            del self.held[code]
            self.output.send(code, False)
        elif count > 1:
            self.held[code] = count - 1

    def release_output(self, code):
        try:
            self.change_output(code, False)
        except OSError as error:
            self.report(str(error))

    def actions(self, binding):
        own = []
        remaining = None if binding.repeat or binding.while_held else max(1, binding.repeat_count)

        def down(code):
            self.change_output(code, True)
            own.append(code)

        def up(code):
            own.remove(code)
            self.release_output(code)

        try:
            while True:
                waited = False
                for index, step in enumerate(binding.steps):
                    if index and index % 64 == 0:
                        # Let the input loop handle stop events in long runs of immediate steps.
                        yield 0
                    operation, code = step.operation, step.button
                    if operation == TAP:
                        self.tap_output(code)
                    elif operation == DOWN:
                        down(code)
                    elif operation == UP:
                        up(code)
                    elif operation == HOLD:
                        down(code)
                        yield step.milliseconds
                        waited = True
                        up(code)
                    elif operation == WAIT:
                        yield step.milliseconds
                        waited = True
                    elif operation in {COMMAND, TEXT}:
                        with self.output.start_job(operation, step.value) as process:
                            deadline = monotonic() + 4 if operation == TEXT else None
                            while (result := process.poll()) is None:
                                timeout = ceil((deadline - monotonic()) * 1000) if deadline is not None else None
                                if timeout is not None and timeout <= 0:
                                    raise RuntimeError("クリップボードにアクセスできませんでした。")
                                yield ProcessWait(process, timeout)
                                waited = True
                            if result:
                                raise RuntimeError(f"処理 {operation} が終了コード {result} を返しました。")
                        if operation == TEXT:
                            bridge_delay = self.output.clipboard_bridge_delay
                            if bridge_delay:
                                yield bridge_delay
                            ctrl, letter = self.output.paste_keys
                            if ctrl not in own:
                                down(ctrl)
                            else:
                                ctrl = None
                            if letter in own:
                                raise RuntimeError("Vキーの解放後に文字入力を指定してください。")
                            down(letter)
                            # Give the receiving application time to request clipboard data.
                            yield 30
                            waited = True
                            up(letter)
                            if ctrl is not None:
                                up(ctrl)
                if remaining is not None:
                    remaining -= 1
                    if not remaining:
                        break
                yield 0 if waited else 1
        finally:
            for code in reversed(own):
                self.release_output(code)
