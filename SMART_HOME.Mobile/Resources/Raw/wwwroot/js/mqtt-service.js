const TOPIC_PREFIX = "dinishome/dini_rahasia_99";
const MQTT_BROKER = "wss://broker.emqx.io:8084/mqtt";

let client = null;
let appData = {
    houseTitle: "Dini's Home",
    waTargetPhone: "083816514500, 087726211813",
    waToken: "wtBZywgFq6zV2C5JbNCc",
    houseCapacityWatt: 1300,
    acTemp: 24,
    isDoorLocked: true,
    devices: [],
    schedules: []
};

// Muat data dari memori browser jika ada
try {
    const saved = localStorage.getItem("dinis_home_app_data");
    if (saved) appData = { ...appData, ...JSON.parse(saved) };
} catch { }

function saveState() {
    localStorage.setItem("dinis_home_app_data", JSON.stringify(appData));
}

// Inisialisasi koneksi Cloud & minta data Desktop
function initMqtt(onUpdateCallback) {
    client = mqtt.connect(MQTT_BROKER, {
        clientId: "dini_web_" + Math.random().toString(16).slice(2, 8),
        clean: true
    });

    client.on("connect", () => {
        // MINTA DATA ASLI DARI DESKTOP
        client.publish(`${TOPIC_PREFIX}/cmd/request_sync`, "SYNC");
        client.subscribe(`${TOPIC_PREFIX}/state/#`);
    });

    client.on("message", (topic, payload) => {
        const val = payload.toString();

        // 1. Terima Daftar Alat Asli dari Desktop WPF
        if (topic === `${TOPIC_PREFIX}/state/devices_json`) {
            try {
                const list = JSON.parse(val);
                if (Array.isArray(list) && list.length > 0) {
                    appData.devices = list;
                    saveState();
                }
            } catch { }
        }
        // 2. Terima Daftar Jadwal Asli dari Desktop WPF
        else if (topic === `${TOPIC_PREFIX}/state/schedules_json`) {
            try {
                const list = JSON.parse(val);
                if (Array.isArray(list) && list.length > 0) {
                    appData.schedules = list;
                    saveState();
                }
            } catch { }
        }
        // 3. Status saklar & sensor
        else if (topic === `${TOPIC_PREFIX}/state/lamp`) {
            const on = (val === "ON");
            appData.devices.filter(d => (d.Category || d.category) === "Lampu").forEach(d => {
                if (d.IsActive !== undefined) d.IsActive = on;
                d.active = on;
            });
        } else if (topic === `${TOPIC_PREFIX}/state/fan`) {
            const dev = appData.devices.find(d => (d.Category || d.category) === "Kipas");
            if (dev) { if (dev.IsActive !== undefined) dev.IsActive = (val === "ON"); dev.active = (val === "ON"); }
        } else if (topic === `${TOPIC_PREFIX}/state/pump`) {
            const dev = appData.devices.find(d => (d.Category || d.category) === "Pompa Air");
            if (dev) { if (dev.IsActive !== undefined) dev.IsActive = (val === "ON"); dev.active = (val === "ON"); }
        } else if (topic === `${TOPIC_PREFIX}/state/ac`) {
            const dev = appData.devices.find(d => (d.Category || d.category) === "AC");
            if (dev) { if (dev.IsActive !== undefined) dev.IsActive = (val === "ON"); dev.active = (val === "ON"); }
        } else if (topic === `${TOPIC_PREFIX}/state/ac_temp`) {
            appData.acTemp = Number(val) || 24;
        } else if (topic === `${TOPIC_PREFIX}/state/lock`) {
            appData.isDoorLocked = (val === "LOCK");
        } else if (topic === `${TOPIC_PREFIX}/state/total_watt`) {
            appData.currentWatt = Number(val) || 0;
        } else if (topic === `${TOPIC_PREFIX}/state/pln_watt`) {
            appData.houseCapacityWatt = Number(val) || 1300;
        }

        saveState();
        if (onUpdateCallback) onUpdateCallback(topic, val);
    });
}

function sendCmd(cmd, val) {
    if (client && client.connected) {
        client.publish(`${TOPIC_PREFIX}/cmd/${cmd}`, val);
    }
}