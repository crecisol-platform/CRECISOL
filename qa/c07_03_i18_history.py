#!/usr/bin/env python3
"""Bounded offline scan of every object reachable from explicitly named tips.
Never print matched text, file contents, member names, or credential digests.
High-confidence shape rules, not a general-purpose secret detector or SAST.
"""
import collections
import io
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import zipfile

ROOT=Path(__file__).resolve().parents[1]
MAIN="b794181148d2c5e36c1c88127f19a8a9082acff5"
BASE="81aa163295f4da95aaff1cf5ffd89afdd6d07b02"
MAX_OBJECTS=100_000
MAX_OBJECT=32*1024*1024
MAX_TOTAL=2*1024*1024*1024
MAX_ARCHIVE=64*1024*1024
MAX_EXPANDED=1024*1024*1024
MAX_MEMBERS=4096
MAX_DEPTH=2
OID=re.compile(rb"[0-9a-f]{40}")
# Bounded expressions, no generic passwords or entropy-only classifications.
# Literal delimiters split to avoid a detector matching its own source.
RULES={
    "github-classic": re.compile(rb"(?<![A-Za-z0-9_])gh[pousr]_[A-Za-z0-9]{36,255}(?![A-Za-z0-9_])"),
    "github-fine-grained": re.compile(rb"(?<![A-Za-z0-9_])github_pat_[A-Za-z0-9_]{50,255}(?![A-Za-z0-9_])"),
    "aws-access-id": re.compile(rb"(?<![A-Z0-9])(?:AKIA|ASIA)[A-Z0-9]{16}(?![A-Z0-9])"),
    "stripe-live": re.compile(rb"(?<![A-Za-z0-9_])(?:sk|rk)_live_[A-Za-z0-9]{20,255}(?![A-Za-z0-9_])"),
    "slack-token": re.compile(rb"(?<![A-Za-z0-9_-])xox[baprs]-[A-Za-z0-9-]{20,255}(?![A-Za-z0-9_-])"),
    "google-api-key": re.compile(rb"(?<![A-Za-z0-9_-])AIza[A-Za-z0-9_-]{35}(?![A-Za-z0-9_-])"),
    "npm-token": re.compile(rb"(?<![A-Za-z0-9_])npm_[A-Za-z0-9]{36}(?![A-Za-z0-9_])"),
    "pypi-token": re.compile(rb"(?<![A-Za-z0-9_-])pypi-AgEIcHlwaS5vcmc[A-Za-z0-9_-]{30,512}(?![A-Za-z0-9_-])"),
    "openai-project": re.compile(rb"(?<![A-Za-z0-9_-])sk-(?:proj|svcacct)-[A-Za-z0-9_-]{40,512}(?![A-Za-z0-9_-])"),
    "pem-private-material": re.compile(rb"-----BEGIN (?:RSA |EC |DSA |OPENSSH |ENCRYPTED )?PRIVATE KEY-----[ \t]*\r?\n(?:[A-Za-z0-9+/=]{32,128}[ \t]*\r?\n){1,80}-----END (?:RSA |EC |DSA |OPENSSH |ENCRYPTED )?PRIVATE KEY-----"),
}
class Blocked(Exception):
    pass
def need(ok,reason):
    if not ok: raise Blocked(reason)
def git(root,*args,input_data=None):
    env=dict(os.environ,GIT_NO_REPLACE_OBJECTS="1",GIT_TERMINAL_PROMPT="0")
    p=subprocess.run(["git",*args],cwd=root,env=env,input=input_data,
                     stdout=subprocess.PIPE,stderr=subprocess.DEVNULL,check=False,timeout=90)
    need(p.returncode==0,"git object operation failed")
    return p.stdout
def rules(data):
    return {name for name,pattern in RULES.items() if pattern.search(data)}
def inspect(data,stats,depth=0):
    hits=rules(data)
    # UTF-16 with BOM is explicitly decoded; arbitrary encodings/obfuscation
    # and encrypted payloads are not declared covered.
    if data.startswith((b"\xff\xfe",b"\xfe\xff")):
        try: hits |= rules(data.decode("utf-16",errors="strict").encode("utf-8"))
        except UnicodeError: raise Blocked("invalid UTF-16 material")
        stats["utf16"]+=1
    # OOXML/ZIP is processed in memory with strict entry and expansion limits.
    # No extractall, filesystem writes, or archive-member paths in diagnostics.
    if data.startswith((b"PK\x03\x04",b"PK\x05\x06",b"PK\x07\x08")):
        need(depth<MAX_DEPTH,"archive depth budget exceeded")
        try:
            with zipfile.ZipFile(io.BytesIO(data)) as z:
                entries=z.infolist()
                need(len(entries)<=MAX_MEMBERS,"archive entry budget exceeded")
                need(sum(x.file_size for x in entries)<=MAX_ARCHIVE,"archive expansion budget exceeded")
                stats["archives"]+=1
                for member in entries:
                    need(not member.flag_bits&1,"encrypted ZIP member unscannable")
                    need(member.file_size<=MAX_OBJECT,"archive member size exceeded")
                    hits |= rules(member.filename.encode("utf-8"))
                    if member.is_dir(): continue
                    stats["expanded_bytes"]+=member.file_size
                    need(stats["expanded_bytes"]<=MAX_EXPANDED,"total expansion budget exceeded")
                    with z.open(member) as f: payload=f.read(member.file_size+1)
                    need(len(payload)==member.file_size,"archive member truncated")
                    stats["members"]+=1
                    hits |= inspect(payload,stats,depth+1)
        except (zipfile.BadZipFile,RuntimeError,NotImplementedError,OSError,ValueError) as exc:
            raise Blocked("ZIP cannot be completely inspected") from None
    if data.startswith(b"%PDF-"): stats["pdf_raw_only"]+=1
    return hits
def enumerate_objects(root,tips):
    need(git(root,"rev-parse","--is-shallow-repository").strip()==b"false","shallow history")
    need(tips and all(OID.fullmatch(t.encode()) for t in tips),"exact commit tips required")
    for tip in tips:
        need(git(root,"cat-file","-t",tip).strip()==b"commit","tip is not a commit")
    ids=git(root,"rev-list","--objects","--no-object-names",*tips).splitlines()
    need(0<len(ids)<=MAX_OBJECTS and len(set(ids))==len(ids) and all(OID.fullmatch(x) for x in ids),
         "incomplete or oversized object enumeration")
    metadata=git(root,"cat-file","--batch-check=%(objectname) %(objecttype) %(objectsize)",
                 input_data=b"\n".join(ids)+b"\n").splitlines()
    need(len(metadata)==len(ids),"object metadata missing")
    rows=[]
    for oid,line in zip(ids,metadata):
        fields=line.split()
        need(len(fields)==3 and fields[0]==oid and fields[1] in (b"blob",b"commit",b"tree",b"tag")
             and fields[2].isdigit(),"unreadable object")
        size=int(fields[2])
        need(0<=size<=MAX_OBJECT,"object exceeds scan budget")
        rows.append((oid,fields[1],size))
    need(sum(x[2] for x in rows)<=MAX_TOTAL,"history scan byte budget exceeded")
    return rows
def chunks(rows):
    batch=[]; size=0
    for row in rows:
        if batch and (len(batch)>=64 or size+row[2]>8*1024*1024):
            yield batch;batch=[];size=0
        batch.append(row);size+=row[2]
    if batch: yield batch
def scan(root,tips,emit=True):
    rows=enumerate_objects(root,tips)
    stats=collections.Counter()
    findings=[]
    for group in chunks(rows):
        raw=git(root,"cat-file","--batch",input_data=b"".join(oid+b"\n" for oid,_,_ in group))
        pos=0
        for oid,kind,size in group:
            newline=raw.find(b"\n",pos)
            need(newline>=pos,"missing object header")
            need(raw[pos:newline]==oid+b" "+kind+b" "+str(size).encode(),"object identity or size mismatch")
            start=newline+1;end=start+size
            need(end<len(raw) and raw[end:end+1]==b"\n","incomplete object payload")
            payload=raw[start:end]
            stats[kind.decode()]+=1
            stats["raw_bytes"]+=size
            # Tree object contents are filename plus binary object IDs; scanning
            # raw bytes also covers tracked filenames, without printing them.
            hits=inspect(payload,stats) if kind!=b"tree" else rules(payload)
            for rule in sorted(hits): findings.append((oid.decode(),rule))
            pos=end+1
        need(pos==len(raw),"unexpected object stream suffix")
    need(sum(stats[k] for k in ("blob","commit","tree","tag"))==len(rows),"scan coverage mismatch")
    if emit:
        for oid,rule in findings[:100]:
            print("I18 credential-shaped finding: object="+oid+" rule="+rule)
        print("I18 coverage: "+" ".join(k+"="+str(stats[k]) for k in
          ("commit","tree","blob","tag","raw_bytes","archives","members","expanded_bytes","utf16","pdf_raw_only"))+
          " findings="+str(len(findings)))
    return stats,findings
def zipped(data):
    out=io.BytesIO()
    with zipfile.ZipFile(out,"w",compression=zipfile.ZIP_DEFLATED) as z:z.writestr("synthetic.xml",data)
    return out.getvalue()
def self_test():
    # These are inert constructed shapes, never credentials or persisted in
    # CRECISOL. A disposable Git fixture proves deleted-history coverage.
    samples={
      "github-classic":b"gh"+b"p_"+b"a"*36,
      "github-fine-grained":b"github_"+b"pat_"+b"b"*60,
      "aws-access-id":b"AK"+b"IA"+b"Z"*16,
      "stripe-live":b"sk_"+b"live_"+b"c"*24,
      "slack-token":b"xox"+b"b-"+b"d"*24,
      "google-api-key":b"AI"+b"za"+b"e"*35,
      "npm-token":b"npm"+b"_"+b"f"*36,
      "pypi-token":b"pypi-"+b"AgEIcHlwaS5vcmc"+b"g"*40,
      "openai-project":b"sk-"+b"proj-"+b"h"*64,
      "pem-private-material":b"-----BEGIN "+b"PRIVATE KEY-----\n"+b"A"*64+b"\n-----END "+b"PRIVATE KEY-----",
    }
    checks=0
    for name,value in samples.items():
        need(name in rules(value),"missing detector "+name);checks+=1
    need(not rules(b"synthetic-not-a-token github.example SHA256 0123456789abcdef"),"false positive control");checks+=1
    sample=samples["github-classic"]
    for payload in (zipped(sample),sample.decode().encode("utf-16"),zipped(zipped(sample))):
        need("github-classic" in inspect(payload,collections.Counter()),"encoded detector");checks+=1
    for invalid in (b"PK\x03\x04broken",zipped(zipped(zipped(sample)))):
        try:inspect(invalid,collections.Counter())
        except Blocked:checks+=1
        else:raise Blocked("incomplete archive accepted")
    with tempfile.TemporaryDirectory(prefix="crecisol-i18-synthetic-") as tmp:
        root=Path(tmp)
        git(root,"init","-q")
        git(root,"config","user.email","synthetic@example.test")
        git(root,"config","user.name","Synthetic fixture")
        (root/"deleted.txt").write_bytes(sample)
        git(root,"add","deleted.txt");git(root,"commit","-qm","synthetic initial")
        git(root,"rm","-q","deleted.txt");git(root,"commit","-qm","synthetic removal")
        tip=git(root,"rev-parse","HEAD").decode().strip()
        stats,found=scan(root,[tip],False)
        need(stats["commit"]==2 and any(rule=="github-classic" for _,rule in found),"deleted history skipped");checks+=1
        clone=root/"shallow"
        git(root,"clone","-q","--depth=1","file://"+str(root),str(clone))
        try:scan(clone,[tip],False)
        except Blocked:checks+=1
        else:raise Blocked("shallow clone accepted")
        try:scan(root,["0"*40],False)
        except Blocked:checks+=1
        else:raise Blocked("missing tip accepted")
    print("PASS I18 detector self-test: "+str(checks)+" controls including removed history and archive bounds")
def main():
    need(len(sys.argv)==2 and sys.argv[1] in ("self-test","scan"),"invalid mode")
    if sys.argv[1]=="self-test":self_test();return
    tip=git(ROOT,"rev-parse","HEAD").decode().strip()
    need(git(ROOT,"merge-base",BASE,tip).decode().strip()==BASE,"unexpected dev lineage")
    print("I18 exact tips: "+tip+" "+MAIN)
    stats,findings=scan(ROOT,[tip,MAIN])
    need(not findings,"credential-shaped material requires review; no automatic exceptions")
    print("PASS I18 reachable object scan: no configured high-confidence shape findings")
if __name__=="__main__":
    try:main()
    except Blocked as exc:
        print("I18 NO-GO: "+str(exc),file=sys.stderr);sys.exit(1)
    except Exception:
        # No traceback with potentially sensitive values or paths.
        print("I18 NO-GO: unclassified scan error",file=sys.stderr);sys.exit(1)
