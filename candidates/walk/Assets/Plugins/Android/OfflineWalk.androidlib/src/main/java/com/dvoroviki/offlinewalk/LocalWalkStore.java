package com.dvoroviki.offlinewalk;

import java.io.*;
import java.nio.file.*;
import java.security.MessageDigest;
import java.util.*;

/** Own-profile local measurements only. Closed records themselves are findings; no reward ledger. */
public final class LocalWalkStore {
    public static final int LIMIT = 64, MAX_POINTS = 512;
    public static final long MAX_NS = 4L * 60 * 60 * 1000000000L;
    public static final class Point {
        public long counter, event, observed;
        Point(long c,long e,long o) { counter=c;event=e;observed=o; }
    }
    public static final class Session {
        public String id, profile, boot, epoch, phase="starting", reason="";
        public long start, registrationBegin, registrationEnd, cutoff, closed;
        public final List<Point> points=new ArrayList<>();
        public long steps() { return points.size()<2?0:points.get(points.size()-1).counter-points.get(0).counter; }
        public boolean active() { return phase.equals("starting")||phase.equals("measuring")||phase.equals("closing"); }
        public boolean finding() { return phase.equals("closed") && steps()>0; }
    }
    private final Path directory, file;
    private final String profile;
    private final List<Session> sessions=new ArrayList<>();
    public LocalWalkStore(Path appRoot,String profile) throws IOException {
        if(!profile.equals("hq-demo-a")&&!profile.equals("hq-demo-b"))throw new IOException("foreign_profile");
        this.profile=profile;directory=appRoot.resolve("OfflineWalkService-v1").resolve(profile).toAbsolutePath().normalize();
        file=directory.resolve("sessions.bin");plain(directory);if(Files.exists(file))read();
    }
    private static void plain(Path p)throws IOException {
        for(Path q=p;q!=null;q=q.getParent())if(Files.isSymbolicLink(q))throw new IOException("reparse");
    }
    public Session get(String id)throws IOException {
        for(Session s:sessions)if(s.id.equals(id))return s;throw new IOException("foreign_session");
    }
    public Session latest(){return sessions.isEmpty()?null:sessions.get(sessions.size()-1);}
    public Session active(){for(Session s:sessions)if(s.active())return s;return null;}
    public int findings(){int n=0;for(Session s:sessions)if(s.finding())n++;return n;}
    public Session begin(String id,String boot,String epoch,long now)throws IOException {
        if(active()!=null||sessions.size()>=LIMIT||now<=0||!boot.matches("boot:[0-9]+")||epoch.isEmpty())throw new IOException("start_refused");
        if(!UUID.fromString(id).toString().equals(id))throw new IOException("session_id");
        for(Session s:sessions)if(s.id.equals(id))throw new IOException("duplicate_session");
        Session s=new Session();s.id=id;s.profile=profile;s.boot=boot;s.epoch=epoch;s.start=now;sessions.add(s);save();return s;
    }
    public void registered(String id,String epoch,long begin,long end)throws IOException {
        Session s=owned(id,epoch);if(!s.phase.equals("starting")||s.registrationEnd!=0||begin<s.start||end<begin)throw new IOException("registration");
        s.registrationBegin=begin;s.registrationEnd=end;s.phase="measuring";save();
    }
    private Session owned(String id,String epoch)throws IOException {
        Session s=get(id);if(!s.epoch.equals(epoch))throw new IOException("foreign_process");return s;
    }
    public boolean event(String id,String epoch,String boot,double count,long event,long observed)throws IOException {
        Session s=owned(id,epoch);if(!s.active()||s.registrationEnd==0)return false;
        if(!s.boot.equals(boot)){reject(s,"boot_changed",observed);return false;}
        if(observed<s.registrationEnd||observed-s.start>MAX_NS||event<=0||event>observed||!Double.isFinite(count)||count<0||count>=16777216||count!=Math.rint(count)){reject(s,"invalid_sample",observed);return false;}
        // A pre-registration/cached event cannot establish or move this session's baseline.
        if(event<s.registrationEnd)return false;
        if(s.cutoff>0&&event>s.cutoff)return false;
        if(s.points.isEmpty()){
            if(s.phase.equals("closing"))return false;
            s.points.add(new Point((long)count,event,observed));save();return true;
        }
        Point last=s.points.get(s.points.size()-1);
        if(event==last.event&&(long)count==last.counter)return false;
        if((long)count<last.counter||event<=last.event||observed<last.observed){reject(s,"counter_or_time_reset",observed);return false;}
        if(s.points.size()>=MAX_POINTS){reject(s,"capacity",observed);return false;}
        s.points.add(new Point((long)count,event,observed));save();return true;
    }
    public void requestClose(String id,String epoch,long cutoff)throws IOException {
        Session s=owned(id,epoch);if(!s.active()||s.phase.equals("closing"))return;
        if(cutoff<s.start)throw new IOException("close_time");s.cutoff=cutoff;s.phase="closing";save();
    }
    public void close(String id,String epoch,String boot,long now,boolean permitted)throws IOException {
        Session s=owned(id,epoch);if(!s.active())return;
        if(!permitted||!boot.equals(s.boot)||now<s.cutoff||now-s.start>MAX_NS||!s.phase.equals("closing")) {reject(s,"close_unproven",now);return;}
        s.closed=now;s.phase="closed";s.reason=s.points.isEmpty()?"no_baseline":s.steps()==0?"zero":"";save();
    }
    public void rejectActive(String reason,long now)throws IOException {Session s=active();if(s!=null)reject(s,reason,now);}
    private void reject(Session s,String reason,long now)throws IOException {s.phase="rejected";s.reason=reason;s.closed=Math.max(now,s.start);save();}
    private void validate()throws IOException {
        if(sessions.size()>LIMIT)throw new IOException("capacity");Set<String> ids=new HashSet<>();int active=0;
        for(Session s:sessions){
            if(!ids.add(s.id)||!UUID.fromString(s.id).toString().equals(s.id)||!s.profile.equals(profile)||!s.boot.matches("boot:[0-9]+")||s.epoch.isEmpty()||s.start<=0||s.points.size()>MAX_POINTS)throw new IOException("identity");
            if(!Arrays.asList("starting","measuring","closing","closed","rejected").contains(s.phase))throw new IOException("phase");
            if(s.active())active++;
            if(s.registrationEnd!=0&&(s.registrationBegin<s.start||s.registrationEnd<s.registrationBegin))throw new IOException("registration");
            Point previous=null;for(Point p:s.points){
                if(s.registrationEnd==0||p.event<s.registrationEnd||p.observed<p.event||p.counter<0||p.counter>=16777216||previous!=null&&(p.counter<previous.counter||p.event<=previous.event||p.observed<previous.observed))throw new IOException("continuity");previous=p;
            }
            if(s.phase.equals("closed")&&(s.cutoff<s.start||s.closed<s.cutoff||s.closed-s.start>MAX_NS||previous!=null&&previous.event>s.cutoff))throw new IOException("closed");
        }
        if(active>1)throw new IOException("ambiguous_active");
    }
    private byte[] encode()throws IOException {
        validate();ByteArrayOutputStream bytes=new ByteArrayOutputStream();try(DataOutputStream d=new DataOutputStream(bytes)){
            d.writeInt(1);d.writeUTF(profile);d.writeInt(sessions.size());for(Session s:sessions){
                d.writeUTF(s.id);d.writeUTF(s.profile);d.writeUTF(s.boot);d.writeUTF(s.epoch);d.writeUTF(s.phase);d.writeUTF(s.reason);
                d.writeLong(s.start);d.writeLong(s.registrationBegin);d.writeLong(s.registrationEnd);d.writeLong(s.cutoff);d.writeLong(s.closed);d.writeInt(s.points.size());
                for(Point p:s.points){d.writeLong(p.counter);d.writeLong(p.event);d.writeLong(p.observed);}
            }
        }return bytes.toByteArray();
    }
    private static byte[] digest(byte[] b)throws IOException {try{return MessageDigest.getInstance("SHA-256").digest(b);}catch(Exception e){throw new IOException(e);}}
    private void save()throws IOException {
        byte[] payload=encode();if(payload.length>1024*1024)throw new IOException("size");plain(directory);Files.createDirectories(directory);plain(file);
        Path temp=Files.createTempFile(directory,"pending-",".bin");
        try(FileOutputStream f=new FileOutputStream(temp.toFile())){f.write(payload);f.write(digest(payload));f.getFD().sync();}
        Files.move(temp,file,StandardCopyOption.ATOMIC_MOVE,StandardCopyOption.REPLACE_EXISTING);
        byte[] actual=Files.readAllBytes(file);if(actual.length!=payload.length+32||!Arrays.equals(Arrays.copyOf(actual,payload.length),payload)||!Arrays.equals(Arrays.copyOfRange(actual,payload.length,actual.length),digest(payload)))throw new IOException("readback");
    }
    private void read()throws IOException {
        plain(file);if(!Files.isRegularFile(file)||Files.size(file)>1024*1024+32)throw new IOException("size");byte[] b=Files.readAllBytes(file);if(b.length<32)throw new IOException("truncated");
        byte[] payload=Arrays.copyOf(b,b.length-32);if(!Arrays.equals(digest(payload),Arrays.copyOfRange(b,b.length-32,b.length)))throw new IOException("checksum");
        try(DataInputStream d=new DataInputStream(new ByteArrayInputStream(payload))){
            if(d.readInt()!=1||!d.readUTF().equals(profile))throw new IOException("profile_schema");int n=d.readInt();if(n<0||n>LIMIT)throw new IOException("capacity");
            for(int i=0;i<n;i++){Session s=new Session();s.id=d.readUTF();s.profile=d.readUTF();s.boot=d.readUTF();s.epoch=d.readUTF();s.phase=d.readUTF();s.reason=d.readUTF();s.start=d.readLong();s.registrationBegin=d.readLong();s.registrationEnd=d.readLong();s.cutoff=d.readLong();s.closed=d.readLong();int points=d.readInt();if(points<0||points>MAX_POINTS)throw new IOException("points");for(int k=0;k<points;k++)s.points.add(new Point(d.readLong(),d.readLong(),d.readLong()));sessions.add(s);}
            if(d.read()!=-1)throw new IOException("trailing");
        }validate();
    }
}
