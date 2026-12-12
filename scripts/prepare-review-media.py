"""Prepare browser media offline from two approved recordings and editor-selected in points."""
import argparse
import os
from pathlib import Path
import shutil
import subprocess
import tempfile


def encode(june, august, june_start, august_start, output):
    output.mkdir()
    def ffmpeg(*args):
        subprocess.run(["ffmpeg", "-nostdin", "-v", "error", "-n", *map(str,args)], check=True)
    with tempfile.TemporaryDirectory(dir=output.parent) as scratch:
        segments = []
        for source, name, start in [(june,"june",june_start),(august,"august",august_start)]:
            duration = float(subprocess.check_output(["ffprobe","-v","error","-show_entries","format=duration",
                "-of","default=nw=1:nk=1",str(source)],text=True))
            if start < 0 or start + 6 > duration:
                raise ValueError(f"{name} needs a six-second excerpt inside the recording.")
            # Keep full-length recordings silent during internal review while music rights are unresolved.
            ffmpeg("-i",source,"-map","0:v:0","-an","-map_metadata","-1","-vf","scale='min(1024,iw)':-2",
                   "-c:v","libx264","-pix_fmt","yuv420p","-crf","25","-movflags","+faststart",output/(name+".mp4"))
            ffmpeg("-ss",start,"-i",source,"-frames:v","1","-vf","scale=640:-2","-map_metadata","-1",output/(name+".jpg"))
            clip=Path(scratch)/(name+".mp4")
            ffmpeg("-ss",start,"-i",source,"-t","6","-an","-vf","scale=640:360:force_original_aspect_ratio=decrease,pad=640:360:(ow-iw)/2:(oh-ih)/2,fps=24,setsar=1",
                   "-c:v","libx264","-pix_fmt","yuv420p","-crf","26","-map_metadata","-1",clip)
            segments.append(clip)
        sequence=Path(scratch)/"clips.txt"
        sequence.write_text("".join(f"file '{p.name}'\n" for p in segments),encoding="ascii")
        ffmpeg("-f","concat","-safe","1","-i",sequence,"-c","copy","-an","-movflags","+faststart",output/"hero.mp4")
        shutil.copyfile(output/"june.jpg",output/"hero.jpg")


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--june",type=Path,required=True)
    parser.add_argument("--august",type=Path,required=True)
    parser.add_argument("--june-start",type=float,required=True)
    parser.add_argument("--august-start",type=float,required=True)
    args=parser.parse_args()
    base=Path(os.environ["LOCALAPPDATA"])/"LigaCup"/"LIGA4-review"
    base.mkdir(parents=True,exist_ok=True)
    destination=Path(tempfile.mkdtemp(prefix="session-",dir=base))/"private-media"
    encode(args.june,args.august,args.june_start,args.august_start,destination)
    print(destination)


if __name__=="__main__":
    main()
