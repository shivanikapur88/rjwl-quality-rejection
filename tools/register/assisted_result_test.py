"""F6. A missing connected scenario must be named even if the process simply exits."""
import unittest
from verify import assisted_result, ASSISTED

class Connected(unittest.TestCase):
    def test_reports_absence_with_or_without_diagnostic(self):
        for diagnostic in ('', 'FAIL '+ASSISTED[0]+' synthetic example'):
            log=''.join('PASS '+entry+'\n' for entry in ASSISTED[1:])+diagnostic
            passed, ok, reasons=assisted_result(1,log)
            self.assertFalse(ok)
            self.assertEqual(passed,len(ASSISTED)-1)
            self.assertEqual('Missing: '+ASSISTED[0], reasons[0])
            if diagnostic:
                self.assertIn(diagnostic,reasons)

    def test_require_exactly_once_without_failures(self):
        log=''.join('PASS '+entry+'\n' for entry in ASSISTED)
        self.assertTrue(assisted_result(0,log)[1])
        for extra in ['PASS '+ASSISTED[1], 'FAIL synthetic example']:
            count, good, _=assisted_result(0,log+extra)
            self.assertFalse(good)
            self.assertEqual(len(ASSISTED),count)

if __name__=='__main__':
    unittest.main()
