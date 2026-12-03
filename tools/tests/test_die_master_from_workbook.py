"""Synthetic workbooks only. Run: python3 -m unittest discover -s tools/tests"""
import json, os, subprocess, sys, tempfile, unittest
import openpyxl

TOOL = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "die_master_from_workbook.py")


def book(rows, path):
    wb = openpyxl.Workbook(); ws = wb.active
    ws.append(["Month", "Synthetic", None, "Die Wise Defect Wise Rejection"])
    ws.append(["Model Name", "Cavity No.", "Production"])
    ws.append([None, None, None, "Warm-Up", "Bore B/H"])
    for r in rows:
        ws.append(r)
    wb.save(path)


class DieMaster(unittest.TestCase):
    def run_tool(self, rows, out=None):
        d = tempfile.mkdtemp()
        src = os.path.join(d, "die.xlsx"); book(rows, src)
        out = out or os.path.join(d, "dies.json")
        p = subprocess.run([sys.executable, "-I", TOOL, src, out], capture_output=True, text=True)
        return p, out

    def test_reads_model_and_cavity_rows_until_total_and_carries_merged_models(self):
        p, out = self.run_tool([["SYN A", "S1", 10], [None, "s2", 5], ["SYN  B", "S1", 7], ["Total", None, 22], ["SYN C", "S1", 1]])
        self.assertEqual(p.returncode, 0, p.stderr)
        self.assertEqual(json.load(open(out)), [{"model": "SYN A", "cavity": "S1"}, {"model": "SYN A", "cavity": "S2"}, {"model": "SYN B", "cavity": "S1"}])
        self.assertIn("2 models, 3 dies written (1 rows took the model from the row above)", p.stdout)
        self.assertNotIn("SYN", p.stdout)   # only counts are printed

    def test_refuses_duplicates_bad_cavities_and_output_inside_the_repository(self):
        self.assertIn("appear twice", self.run_tool([["SYN A", "S1"], ["syn a", "S1"]])[0].stderr)
        self.assertIn("not a cavity number", self.run_tool([["SYN A", "cavity one"]])[0].stderr)
        self.assertIn("no model above", self.run_tool([[None, "S1"]])[0].stderr)
        inside = os.path.join(os.path.dirname(TOOL), "dies.json")
        p, _ = self.run_tool([["SYN A", "S1"]], inside)
        self.assertIn("inside the repository", p.stderr)
        self.assertFalse(os.path.exists(inside))


if __name__ == "__main__":
    unittest.main()
