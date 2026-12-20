#!/usr/bin/env python3
"""Compare original resources, PIT interval pairs, WAV sample bytes and client pixels.
No tolerance is used for a PASS. Images require Pillow (pip install Pillow).
"""
import argparse, hashlib, sys, wave
from pathlib import Path

def verify_assets(root):
    manifest=root/'Tools'/'OriginalAssets.sha256'
    failures=[]
    lines=manifest.read_text().splitlines()
    for line in lines:
        expected,name=line.split('  ',1)
        f=root/name
        if not f.is_file() or hashlib.sha256(f.read_bytes()).hexdigest()!=expected:
            failures.append(name)
    for name in failures:print("Missing or changed:",name)
    print(f"{len(lines)-len(failures)}/{len(lines)} original resource files match")
    return not failures

def compare(a,b,unit,label):
    if len(a)%unit or len(b)%unit:
        raise ValueError(f"Invalid {label} length: must be divisible by {unit}")
    both=min(len(a),len(b))//unit
    first=None;different=0
    for i in range(both):
        x=i*unit
        if a[x:x+unit]!=b[x:x+unit]:
            first=i if first is None else first;different+=1
    different+=abs(len(a)-len(b))//unit
    if first is None and len(a)!=len(b):first=both
    if first is not None:
        x=first*unit
        print(f"First difference at {label} {first} (byte {x}): original {a[x:x+unit].hex() or 'EOF'}, candidate {b[x:x+unit].hex() or 'EOF'}")
    print(f"{label}: lengths {len(a)//unit}, {len(b)//unit}; {different} different; {'EXACT MATCH' if different==0 else 'NOT IDENTICAL'}")
    return different==0

def wav(path):
    with wave.open(str(path),'rb') as f:
        return (f.getnchannels(),f.getsampwidth(),f.getframerate(),f.getcomptype()),f.readframes(f.getnframes())

def image(path,crop):
    from PIL import Image
    with Image.open(path) as f:
        img=f.convert('RGBA')
        if crop:
            x,y,w,h=crop
            if x<0 or y<0 or w<=0 or h<=0 or x+w>img.width or y+h>img.height:
                raise ValueError("Crop must fit image.")
            img=img.crop((x,y,x+w,y+h))
        return img.size,img.tobytes()

def main():
    p=argparse.ArgumentParser()
    s=p.add_subparsers(dest='mode',required=True)
    m=s.add_parser('assets');m.add_argument('root',nargs='?',type=Path,default=Path(__file__).resolve().parent.parent)
    for name in ['pit','wav','image']:
        m=s.add_parser(name);m.add_argument('original',type=Path);m.add_argument('candidate',type=Path)
        if name=='pit':m.add_argument('--trim-leading-silence',action='store_true',help='Explicitly remove the 1d00 idle prefix independently; raw comparison is default.')
        if name=='image':
            m.add_argument('--original-crop',nargs=4,type=int,metavar=('X','Y','W','H'))
            m.add_argument('--candidate-crop',nargs=4,type=int,metavar=('X','Y','W','H'))
    args=p.parse_args()
    if args.mode=='assets':return verify_assets(args.root)
    if args.mode=='pit':
        a=args.original.read_bytes();b=args.candidate.read_bytes()
        if args.trim_leading_silence:
            if len(a)%2 or len(b)%2:raise ValueError("PIT data must contain complete byte pairs.")
            def trim(t):
                i=0
                while t[i:i+2]==b'\x1d\0':i+=2
                print(f"Removed {i//2} leading silence intervals")
                return t[i:]
            a,b=trim(a),trim(b)
        return compare(a,b,2,'PIT interval (4 ms)')
    if args.mode=='wav':
        fa,a=wav(args.original);fb,b=wav(args.candidate)
        if fa!=fb:print("Different PCM format:",fa,fb);return False
        return compare(a,b,fa[0]*fa[1],'PCM frame')
    fa,a=image(args.original,args.original_crop);fb,b=image(args.candidate,args.candidate_crop)
    if fa!=fb:print("Different client image dimensions:",fa,fb);return False
    return compare(a,b,4,'RGBA pixel')
if __name__=='__main__':
    try:sys.exit(0 if main() else 1)
    except (OSError,ValueError,ImportError,wave.Error) as e:print(e,file=sys.stderr);sys.exit(2)
