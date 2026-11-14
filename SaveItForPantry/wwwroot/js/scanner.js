let html5QrcodeScanner = null;
let scanHandled = false;

async function startScanner(dotNetHelper) {
    const reader = document.getElementById('reader');
    if (!reader) {
        console.error('Element with id "reader" not found.');
        return;
    }

    if (html5QrcodeScanner) {
        try {
            await html5QrcodeScanner.clear();
        } catch (error) {
            console.error("Failed to clear html5QrcodeScanner.", error);
        }
        html5QrcodeScanner = null;
    }

    scanHandled = false;
    html5QrcodeScanner = new Html5QrcodeScanner(
        "reader",
        {
            fps: 10,
            qrbox: { width: 250, height: 250 },
            rememberLastUsedCamera: true,
        },
        false
    );

    html5QrcodeScanner.render((decodedText) => {
        if (scanHandled) {
            return;
        }

        scanHandled = true;
        dotNetHelper.invokeMethodAsync('OnBarcodeScanned', decodedText);
    }, () => {
        // Scan misses are expected while the camera is looking for a code.
    });
}

function stopScanner() {
    if (html5QrcodeScanner) {
        html5QrcodeScanner.clear().catch(error => {
            console.error("Failed to clear html5QrcodeScanner.", error);
        });
        html5QrcodeScanner = null;
    }
}
