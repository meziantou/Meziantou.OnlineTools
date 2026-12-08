// Reads QR codes from the camera or a screen capture.
// Uses BarcodeDetector when the browser supports it, otherwise sends grayscale frames to .NET.
// Large enough for a 2 × 2 grid of QR codes filling half of the frame (about 3 pixels per module)
const maxManagedFrameSize = 1280;

let state = null;

export async function listCameras() {
    if (!navigator.mediaDevices?.enumerateDevices) {
        return [];
    }

    const devices = await navigator.mediaDevices.enumerateDevices();
    return devices
        .filter(device => device.kind === "videoinput")
        .map((device, index) => ({ id: device.deviceId, label: device.label || `Camera ${index + 1}` }));
}

export async function start(video, source, deviceId, forceManagedDecoder, dotNetReference) {
    stop();

    if (!navigator.mediaDevices) {
        throw new Error("Camera access requires a secure context (HTTPS or localhost).");
    }

    const stream = source === "screen"
        ? await navigator.mediaDevices.getDisplayMedia({ video: true, audio: false })
        : await navigator.mediaDevices.getUserMedia({
            audio: false,
            video: {
                ...(deviceId ? { deviceId: { exact: deviceId } } : { facingMode: { ideal: "environment" } }),
                width: { ideal: 1920 },
                height: { ideal: 1080 },
            },
        });

    const detector = forceManagedDecoder ? null : await createNativeDetector();
    const current = {
        stream,
        video,
        detector,
        dotNetReference,
        stopped: false,
        previousTexts: new Set(),
        canvas: document.createElement("canvas"),
    };
    state = current;

    for (const track of stream.getVideoTracks()) {
        track.addEventListener("ended", () => {
            if (state === current) {
                stop();
                dotNetReference.invokeMethodAsync("OnScanStopped");
            }
        });
    }

    video.muted = true;
    video.playsInline = true;
    video.srcObject = stream;
    await video.play();
    scheduleNextFrame(current);
    return detector ? "native" : "managed";
}

export function stop() {
    const current = state;
    state = null;
    if (!current) {
        return;
    }

    current.stopped = true;
    for (const track of current.stream.getTracks()) {
        track.stop();
    }

    current.video.srcObject = null;
}

export function dispose() {
    stop();
}

async function createNativeDetector() {
    if (!("BarcodeDetector" in window)) {
        return null;
    }

    try {
        const formats = await window.BarcodeDetector.getSupportedFormats();
        return formats.includes("qr_code") ? new window.BarcodeDetector({ formats: ["qr_code"] }) : null;
    } catch {
        return null;
    }
}

function scheduleNextFrame(current) {
    if (current.stopped) {
        return;
    }

    if (current.video.requestVideoFrameCallback) {
        current.video.requestVideoFrameCallback(() => processFrame(current));
    } else {
        requestAnimationFrame(() => processFrame(current));
    }
}

// Only one frame is processed at a time, frames received in the meantime are skipped
async function processFrame(current) {
    if (current.stopped) {
        return;
    }

    try {
        const video = current.video;
        if (video.videoWidth > 0 && video.videoHeight > 0) {
            let texts;
            if (current.detector) {
                const codes = await current.detector.detect(video);
                texts = codes.map(code => code.rawValue);
            } else {
                const scale = Math.min(1, maxManagedFrameSize / Math.max(video.videoWidth, video.videoHeight));
                const width = Math.round(video.videoWidth * scale);
                const height = Math.round(video.videoHeight * scale);
                const canvas = current.canvas;
                canvas.width = width;
                canvas.height = height;
                const context = canvas.getContext("2d", { willReadFrequently: true });
                context.drawImage(video, 0, 0, width, height);
                const rgba = context.getImageData(0, 0, width, height).data;
                const gray = new Uint8Array(width * height);
                for (let i = 0, j = 0; i < gray.length; i++, j += 4) {
                    gray[i] = (rgba[j] * 77 + rgba[j + 1] * 150 + rgba[j + 2] * 29) >> 8;
                }

                texts = await current.dotNetReference.invokeMethodAsync("DecodeFrame", gray, width, height);
            }

            await onTexts(current, texts);
        }
    } catch (error) {
        console.warn("Cannot read the QR code", error);
    }

    scheduleNextFrame(current);
}

// The sender may show several QR codes at once, and each QR code is visible on many consecutive frames
async function onTexts(current, texts) {
    const visibleTexts = new Set(texts.filter(text => text));
    for (const text of visibleTexts) {
        if (current.stopped) {
            return;
        }

        if (!current.previousTexts.has(text)) {
            await current.dotNetReference.invokeMethodAsync("OnQRCodeText", text);
        }
    }

    // Keep the previous texts when nothing is read, so a blurry frame does not cause the same QR codes to be processed again
    if (visibleTexts.size > 0) {
        current.previousTexts = visibleTexts;
    }
}
