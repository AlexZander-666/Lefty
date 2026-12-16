package com.lefty.pet;

import java.nio.*;
import java.nio.file.*;
import java.util.*;

// Compile beside the original Android 1.2 Motion, Sprite, Wardrobe and Effects.
// Store shared scanlines once. Neither desktop app needs a JVM.
public final class PetExport {
    record Row(int[] values) {
        public int hashCode() { return Arrays.hashCode(values); }
        public boolean equals(Object other) {
            return other instanceof Row row && Arrays.equals(values,row.values);
        }
    }
    public static void main(String[] args) throws Exception {
        var actions = Arrays.stream(Motion.Action.values())
            .filter(a -> a == Motion.Action.IDLE || a.playable()).toList();
        if (actions.size()!=64 || Wardrobe.COUNT!=50) throw new IllegalStateException();
        var rows = new LinkedHashMap<Row,Integer>();
        var index = ByteBuffer.allocate(20+50*64*12).order(ByteOrder.LITTLE_ENDIAN);
        var frames = ByteBuffer.allocate(80*1024*1024).order(ByteOrder.LITTLE_ENDIAN);
        index.put("LEFTYP01".getBytes(java.nio.charset.StandardCharsets.US_ASCII))
             .putInt(50).putInt(64).putInt(0);
        var sprite = new Sprite();
        for (int skin=1;skin<=50;skin++) for (var a:actions) {
            var m = new Motion(1789+a.ordinal());
            m.resize(380,320,1);
            double x=m.x,y=m.y;
            m.audition(a);
            boolean idle=a==Motion.Action.IDLE;
            double seconds=idle?4:a.seconds;
            int count=(int)Math.round(seconds*(idle?8:20));
            index.putInt(frames.position()).putInt(count).putInt((int)Math.round(seconds*1000));
            sprite.outfit=skin;
            for (int i=0;i<count;i++) {
                if (idle) { m.time=m.age=i*seconds/count; m.blink=i==21; }
                else if (i>0) m.step(seconds/count,false);
                if (m.action!=a) throw new IllegalStateException(a.name());
                sprite.draw(m);
                frames.putShort((short)Math.round(m.x-x)).putShort((short)Math.round(m.y-y));
                for (int j=0;j<1440;j+=40) {
                    var row=new Row(Arrays.copyOfRange(sprite.pixels,j,j+40));
                    frames.putInt(rows.computeIfAbsent(row,k->rows.size()));
                }
            }
        }
        index.putInt(16,rows.size());
        int start=index.capacity()+160*rows.size();
        for (int p=20;p<index.capacity();p+=12) index.putInt(p,start+index.getInt(p));
        var data=ByteBuffer.allocate(start+frames.position()).order(ByteOrder.LITTLE_ENDIAN);
        data.put(index.array());
        for (var row:rows.keySet()) for (int color:row.values) data.putInt(color);
        data.put(frames.flip());
        System.out.println(rows.size()+" rows, "+data.position()+" bytes");
        Files.write(Path.of(args[0]),data.array());
    }
}
