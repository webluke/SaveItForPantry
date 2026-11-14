function printHtml(htmlContent) {
    const printWindow = window.open('', '_blank');
    if (!printWindow) {
        console.error('Unable to open print window. Check popup blocker settings.');
        return;
    }

    printWindow.document.write(htmlContent);
    printWindow.document.close();
    printWindow.focus();

    const images = Array.from(printWindow.document.images);
    let pending = images.length;
    let printed = false;
    const printOnce = () => {
        if (printed) {
            return;
        }

        printed = true;
        printWindow.print();
    };

    if (pending === 0) {
        printOnce();
        return;
    }

    const done = () => {
        pending -= 1;
        if (pending <= 0) {
            printOnce();
        }
    };

    for (const image of images) {
        if (image.complete) {
            done();
        } else {
            image.addEventListener('load', done);
            image.addEventListener('error', done);
        }
    }

    setTimeout(printOnce, 1500);
}
