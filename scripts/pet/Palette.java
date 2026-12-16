import java.nio.*;
import java.nio.file.*;
import java.util.*;

// Each distinct vector of 50 colors forms one palette entry. Geometry, timing
// and trajectories are identical across outfits and only need storing once.
class Palette {
    record Line(int[] colors) {
        public int hashCode() { return Arrays.hashCode(colors); }
        public boolean equals(Object o) { return o instanceof Line a && Arrays.equals(colors,a.colors); }
    }
    static int intern(Map<Line,Integer> table,int[] values) {
        var found=table.get(new Line(values));
        if (found!=null) return found;
        int id=table.size();
        table.put(new Line(values.clone()),id);
        return id;
    }
    public static void main(String[] args) throws Exception {
        var src=ByteBuffer.wrap(Files.readAllBytes(Path.of(args[0]))).order(ByteOrder.LITTLE_ENDIAN);
        var out=ByteBuffer.allocate(64000000).order(ByteOrder.LITTLE_ENDIAN);
        var palette=new LinkedHashMap<Line,Integer>();
        var lines=new LinkedHashMap<Line,Integer>();
        var frames=ByteBuffer.allocate(2000000).order(ByteOrder.LITTLE_ENDIAN);
        int[] offsets=new int[50], rows=new int[50], colors=new int[50], ids=new int[40];
        int base=20+50*64*12;
        out.put("LEFTYP01".getBytes()).putInt(1).putInt(64).putInt(0);
        for (int a=0;a<64;a++) {
            int pos=20+a*12, n=src.getInt(pos+4);
            out.putInt(frames.position()).putInt(n).putInt(src.getInt(pos+8));
            for (int s=0;s<50;s++) offsets[s]=src.getInt(pos+s*64*12);
            for (int f=0;f<n;f++) {
                int at=f*148;
                int xy=src.getInt(offsets[0]+at);
                frames.putInt(xy);
                for (int start:offsets) if (src.getInt(start+at)!=xy) throw new AssertionError();
                for(int y=0;y<36;y++) {
                    for(int s=0;s<50;s++) rows[s]=base+160*src.getInt(offsets[s]+at+4+y*4);
                    for(int x=0;x<40;x++) {
                        for(int s=0;s<50;s++) colors[s]=src.getInt(rows[s]+4*x);
                        ids[x]=intern(palette,colors);
                    }
                    frames.putInt(intern(lines,ids));
                }
            }
        }
        out.putInt(16,lines.size());
        int first=out.position()+160*lines.size();
        for(int at=20;at<out.position();at+=12) out.putInt(at,first+out.getInt(at));
        for(var line:lines.keySet()) for(int id:line.colors) out.putInt(id);
        out.put(frames.flip());
        int table=out.position();
        for(var entry:palette.keySet()) for(int color:entry.colors) out.putInt(color);
        out.putInt(table);
        System.out.println(lines.size()+" rows, "+palette.size()+" colors, "+out.position()+" bytes");
        Files.write(Path.of(args[1]),Arrays.copyOf(out.array(),out.position()));
    }
}
