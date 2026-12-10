#!/usr/bin/env python3
"""Emit minimal actionable npm advisory metadata, not raw audit JSON.
Reuse the I08 dependency gate separately. No fetch or remediation action.
"""
import collections
import copy
import json
from pathlib import Path
import re
import sys

LEVELS=("info","low","moderate","high","critical")
NAME=re.compile(r"(?:@[a-z0-9._~-]+/)?[a-z0-9._~-]+")
VERSION=re.compile(r"[0-9]+\.[0-9]+\.[0-9]+(?:[-+][0-9A-Za-z.+-]+)?")
ADVISORY=re.compile(r"https://github\.com/advisories/(GHSA-[a-z0-9]{4}-[a-z0-9]{4}-[a-z0-9]{4})")
class Invalid(Exception):
    pass
def need(ok,label):
    if not ok:raise Invalid(label)
def package_name(value):
    need(isinstance(value,str) and len(value)<=214 and NAME.fullmatch(value),"invalid package identifier")
    return value
def version(value):
    need(isinstance(value,str) and len(value)<=128 and VERSION.fullmatch(value),"invalid package version")
    return value
def details(report,lock):
    need(isinstance(report,dict) and not report.get("error") and report.get("auditReportVersion")==2,
         "missing npm v2 audit report")
    entries=report.get("vulnerabilities")
    counts=report.get("metadata",{}).get("vulnerabilities")
    packages=lock.get("packages")
    need(isinstance(entries,dict) and isinstance(counts,dict) and isinstance(packages,dict),
         "missing audit or lock inventory")
    need(len(entries)<=len(packages),"findings exceed lock inventory")
    actual=collections.Counter()
    rows=[]
    for name,item in sorted(entries.items()):
        name=package_name(name)
        need(isinstance(item,dict) and item.get("name")==name,"package identity mismatch")
        severity=item.get("severity")
        need(severity in LEVELS,"unknown advisory severity")
        actual[severity]+=1
        direct=item.get("isDirect")
        need(type(direct) is bool,"missing directness")
        nodes=item.get("nodes")
        need(isinstance(nodes,list) and nodes and len(nodes)==len(set(nodes)),"missing affected nodes")
        resolved=set()
        for node in nodes:
            need(isinstance(node,str) and node in packages and
                 (node=="node_modules/"+name or node.endswith("/node_modules/"+name)),
                 "affected node not in lock")
            resolved.add(version(packages[node].get("version")))
        via=item.get("via")
        need(isinstance(via,list) and via,"missing advisory cause")
        ids=set();parents=set()
        for v in via:
            if isinstance(v,str):
                need(v in entries,"missing transitive advisory cause")
                parents.add(package_name(v));continue
            need(isinstance(v,dict) and type(v.get("source")) is int and v["source"]>0
                 and v.get("severity") in LEVELS,"invalid advisory record")
            # Only allowlisted advisory IDs are emitted; arbitrary URLs, titles,
            # ranges and descriptions are deliberately never printed.
            ids.add("npm-source:"+str(v["source"]))
            url=v.get("url")
            if isinstance(url,str):
                m=ADVISORY.fullmatch(url)
                if m:ids.add(m.group(1))
        fix=item.get("fixAvailable")
        if type(fix) is bool:
            remedy="npm-fix-reported" if fix else "no-npm-fix-reported"
        else:
            need(isinstance(fix,dict) and type(fix.get("isSemVerMajor")) is bool,"invalid remediation metadata")
            remedy=package_name(fix.get("name"))+"@"+version(fix.get("version"))
            remedy+=";major="+str(fix["isSemVerMajor"]).lower()
        rows.append({"package":name,"severity":severity,"versions":sorted(resolved),"direct":direct,
                     "advisories":sorted(ids),"via_packages":sorted(parents),"remediation":remedy})
    need(all(type(counts.get(k)) is int and counts[k]==actual[k] for k in LEVELS)
         and type(counts.get("total")) is int and counts["total"]==len(rows),"audit counts/detail mismatch")
    return rows
def self_test():
    lock={"packages":{"node_modules/synthetic-fixture":{"version":"1.2.3"}}}
    report={"auditReportVersion":2,"vulnerabilities":{"synthetic-fixture":{
        "name":"synthetic-fixture","severity":"moderate","isDirect":True,
        "nodes":["node_modules/synthetic-fixture"],
        "via":[{"source":123,"severity":"moderate","url":"https://github.com/advisories/GHSA-abcd-efgh-ijkl",
                "title":"DO-NOT-EMIT synthetic title","range":"DO-NOT-EMIT range"}],
        "fixAvailable":{"name":"synthetic-fixture","version":"1.2.4","isSemVerMajor":False}}},
        "metadata":{"vulnerabilities":{"info":0,"low":0,"moderate":1,"high":0,"critical":0,"total":1}}}
    row=details(report,lock)
    need(len(row)==1 and row[0]["versions"]==["1.2.3"] and "GHSA-abcd-efgh-ijkl" in row[0]["advisories"]
         and "DO-NOT-EMIT" not in json.dumps(row),"redacted detail control")
    checks=1
    for mutate in (
        lambda x:x["metadata"]["vulnerabilities"].update(moderate=0),
        lambda x:x["vulnerabilities"]["synthetic-fixture"].update(nodes=["untracked"]),
        lambda x:x["vulnerabilities"]["synthetic-fixture"].update(severity="unknown"),
        lambda x:x["vulnerabilities"]["synthetic-fixture"].update(via=["missing"]),
        lambda x:x["vulnerabilities"]["synthetic-fixture"].update(fixAvailable={"name":"bad\ntext"}),
        lambda x:x.update(auditReportVersion=0),
        lambda x:x["vulnerabilities"]["synthetic-fixture"].update(name="other"),
    ):
        changed=copy.deepcopy(report);mutate(changed)
        try:details(changed,lock)
        except Invalid:checks+=1
        else:raise Invalid("malformed finding accepted")
    print(f"PASS I18 advisory detail self-test: {checks} controls")
def main():
    if sys.argv[1:]==["self-test"]:self_test();return
    need(len(sys.argv)==3,"audit and lockfile required")
    report=json.loads(Path(sys.argv[1]).read_bytes())
    lock=json.loads(Path(sys.argv[2]).read_bytes())
    rows=details(report,lock)
    for row in rows:
        print("I18 npm advisory detail: "+json.dumps(row,sort_keys=True,separators=(",",":")))
    print("PASS I18 advisory details: "+str(len(rows))+" findings reconciled to lockfile")
if __name__=="__main__":
    try:main()
    except Invalid as exc:
        print("I18 NO-GO: "+str(exc),file=sys.stderr);sys.exit(1)
    except Exception:
        print("I18 NO-GO: invalid or unreadable npm detail report",file=sys.stderr);sys.exit(1)
