import argparse
import datetime
import os
import sys
import frida

LOG_DIR = r"D:\Game\WLO\ghidra_out"
LOG_FILE = os.path.join(LOG_DIR, "frida_packets.log")
TARGET_EXE = r"D:\Game\WLO\client\aLogin.exe"

JS_CODE = r"""
function bytesToHex(arr) {
    var out = [];
    for (var i = 0; i < arr.length; i++) {
        var b = arr[i] & 0xff;
        out.push((b < 16 ? "0" : "") + b.toString(16).toUpperCase());
    }
    return out.join(" ");
}

function resolveExport(mod, name) {
    try {
        var m = Process.findModuleByName(mod);
        return m ? m.findExportByName(name) : null;
    } catch (e) {
        return null;
    }
}

var sendPtr = resolveExport("ws2_32.dll", "send");
if (sendPtr) {
    Interceptor.attach(sendPtr, {
        onEnter: function (args) {
            var buf = args[1];
            var len = args[2].toInt32();
            if (len > 0 && len <= 4096) {
                var data = buf.readByteArray(len);
                send({ dir: "SEND", len: len }, data);
            }
        }
    });
}

var recvPtr = resolveExport("ws2_32.dll", "recv");
if (recvPtr) {
    Interceptor.attach(recvPtr, {
        onEnter: function (args) {
            this.buf = args[1];
        },
        onLeave: function (retval) {
            var len = retval.toInt32();
            if (len > 0 && len <= 4096 && this.buf) {
                var data = this.buf.readByteArray(len);
                send({ dir: "RECV", len: len }, data);
            }
        }
    });
}

// Also hook decoded packet dispatcher in aLogin.exe (0x006D1A60 if image base is 0x00400000)
var exeMod = Process.findModuleByName("aLogin.exe");
if (exeMod) {
    send({ dir: "INFO", msg: "aLogin.exe base=" + exeMod.base + " size=" + exeMod.size });
}
"""


def main():
    parser = argparse.ArgumentParser(description="Trace WLO aLogin.exe ws2_32 send/recv packets with Frida")
    parser.add_argument("--spawn", action="store_true", help="Launch aLogin.exe under Frida instead of attaching")
    parser.add_argument("--pid", type=int, default=0, help="Target PID (default: find aLogin.exe)")
    args = parser.parse_args()

    os.makedirs(LOG_DIR, exist_ok=True)
    log_fp = open(LOG_FILE, "a", encoding="utf-8")

    spawned_pid = None
    if args.spawn:
        spawned_pid = frida.spawn([TARGET_EXE], cwd=os.path.dirname(TARGET_EXE))
        session = frida.attach(spawned_pid)
    elif args.pid:
        session = frida.attach(args.pid)
    else:
        session = frida.attach("aLogin.exe")

    def on_message(message, data):
        ts = datetime.datetime.now().strftime("%H:%M:%S.%f")[:-3]
        if message["type"] == "send":
            payload = message["payload"]
            d = payload.get("dir", "")
            if d == "INFO":
                line = f"[{ts}] [INFO] {payload.get('msg')}"
            else:
                hex_str = " ".join(f"{b:02X}" for b in data) if data else ""
                line = f"[{ts}] [{d}] len={payload.get('len')} hex={hex_str}"
            print(line, flush=True)
            log_fp.write(line + "\n")
            log_fp.flush()
        elif message["type"] == "error":
            print(f"[{ts}] [ERROR] {message.get('stack', message)}", file=sys.stderr, flush=True)

    script = session.create_script(JS_CODE)
    script.on("message", on_message)
    script.load()
    if spawned_pid is not None:
        frida.resume(spawned_pid)

    print("Frida tracer attached. Press Ctrl+C to stop.", flush=True)
    try:
        sys.stdin.read()
    except KeyboardInterrupt:
        pass
    finally:
        log_fp.close()


if __name__ == "__main__":
    main()
