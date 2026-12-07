import unittest, sys, json, tempfile
from pathlib import Path
from quota import parse_limits, fetch, Window
class Tests(unittest.TestCase):
    def test_windows_and_remaining(self):
        data={'rateLimits':{'primary':{'usedPercent':26,'windowDurationMins':300,'resetsAt':123},'secondary':{'usedPercent':62,'windowDurationMins':10080,'resetsAt':456}}}
        self.assertEqual(parse_limits(data),{'5H':Window(74,123),'7D':Window(38,456)})
    def test_exact_duration_not_order(self):
        self.assertEqual(parse_limits({'rateLimits':{'primary':{'usedPercent':1,'windowDurationMins':60},'secondary':{'usedPercent':100,'windowDurationMins':300}}}),{'5H':Window(0,None)})
    def test_bucket_selection(self):
        w={'primary':{'usedPercent':0,'windowDurationMins':300}}
        self.assertEqual(parse_limits({'rateLimits':{'limitId':'other'},'rateLimitsByLimitId':{'codex':w}}),{'5H':Window(100,None)})
    def test_missing_or_invalid(self):
        self.assertEqual(parse_limits({'rateLimits':{'primary':{'usedPercent':-1,'windowDurationMins':300},'secondary':None}}),{})
    def test_rpc(self):
        script='''import sys,json\nfor line in sys.stdin:\n m=json.loads(line)\n if m.get('method')=='initialize': print(json.dumps({'id':0,'result':{}}),flush=True)\n if m.get('method')=='account/rateLimits/read': print(json.dumps({'id':1,'result':{'rateLimits':{'primary':{'windowDurationMins':300,'usedPercent':30}}}}),flush=True)\n'''
        with tempfile.TemporaryDirectory() as d:
            p=Path(d)/'fake.py'; p.write_text(script)
            self.assertEqual(fetch(argv=[sys.executable,str(p)]),{'5H':Window(70,None)})
if __name__=='__main__': unittest.main()
