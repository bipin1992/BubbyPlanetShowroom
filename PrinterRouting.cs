using System.Drawing.Printing;
using System.Linq;
using System.Windows.Forms;

namespace BubbyPlanetShowroom
{
    internal static class PrinterRouting
    {
        // Set exact Windows printer names here.
        // Keep blank to use system default printer.
        internal const string LabelPrinterName = "BubbyPlanet";
        internal const string ReceiptReturnPrinterName = "Receipt_BubbyPlanet";

        // Testing on  = bill opens on screen.
        // Testing off = shop thermal printer (Receipt_BubbyPlanet).
        internal static bool PrintReceiptToMicrosoftPdf = Testing.Enabled;

        private const string MicrosoftPdfPrinterName = "Microsoft Print to PDF";

        internal static void ApplyLabelPrinter(PrintDocument doc)
        {
            ApplyPrinter(doc, LabelPrinterName);
        }

        internal static void ApplyReceiptReturnPrinter(PrintDocument doc)
        {
            if (PrintReceiptToMicrosoftPdf)
                ApplyPrinter(doc, MicrosoftPdfPrinterName);
            else
                ApplyPrinter(doc, ReceiptReturnPrinterName);
        }

        internal static void PrintReceiptOrReturn(PrintDocument doc)
        {
            if (doc == null)
                return;

            ApplyReceiptReturnPrinter(doc);

            if (!PrintReceiptToMicrosoftPdf)
            {
                doc.Print();
                return;
            }

            using PrintPreviewDialog preview = new PrintPreviewDialog
            {
                Document = doc,
                WindowState = FormWindowState.Maximized,
                UseAntiAlias = true,
                Text = "Bill"
            };
            HidePreviewPrintButton(preview);
            preview.ShowDialog();
        }

        private static void HidePreviewPrintButton(PrintPreviewDialog preview)
        {
            foreach (Control control in preview.Controls)
            {
                if (control is not ToolStrip strip)
                    continue;

                foreach (ToolStripItem item in strip.Items)
                {
                    if (item.Name == "printToolStripButton")
                        item.Visible = false;
                }
            }
        }

        private static void ApplyPrinter(PrintDocument doc, string configuredName)
        {
            if (doc == null)
                return;

            if (!string.IsNullOrWhiteSpace(configuredName))
            {
                bool exists = PrinterSettings.InstalledPrinters
                    .Cast<string>()
                    .Any(p => string.Equals(p, configuredName, System.StringComparison.OrdinalIgnoreCase));

                if (exists)
                    doc.PrinterSettings.PrinterName = configuredName;
            }

            if (doc.PrinterSettings.IsValid)
                return;

            string fallback = PrinterSettings.InstalledPrinters
                .Cast<string>()
                .FirstOrDefault();

            if (!string.IsNullOrWhiteSpace(fallback))
                doc.PrinterSettings.PrinterName = fallback;
        }
    }
}
