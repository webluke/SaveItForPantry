function printHtml(htmlContent) {
    const printWindow = window.open('', '_blank');
    if (!printWindow) {
        console.error('Unable to open print window. Check popup blocker settings.');
        return;
    }
    printWindow.document.write(htmlContent);
    printWindow.document.close();
    printWindow.focus();
    printWindow.print();
}
