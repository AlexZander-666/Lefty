#pragma once
#include <windows.h>
#include <cstdint>
#include <cstring>
#include <string>
#include <vector>

namespace lefty::ui {
// Preserve the original floor(x * 40 / span), floor(y * 36 / height)
// sampling. Compute horizontal indices once and reuse identical scanlines.
inline void scalePet(const uint32_t* grid,uint32_t* dst,int width,int height) {
    if (width<60 || width>2048 || height!=width*5/6) return;
    const int span=height*40/36,left=(width-span)/2;
    unsigned char index[2048];
    for (int x=0;x<span;++x) index[x]=static_cast<unsigned char>(x*40/span);
    int previous=-1;
    for (int y=0;y<height;++y,dst+=width) {
        const int row=y*36/height;
        if (row==previous) {
            std::memcpy(dst,dst-width,width*sizeof(*dst));
            continue;
        }
        const auto src=grid+row*40;
        std::memset(dst,0,left*sizeof(*dst));
        for (int x=0;x<span;++x) dst[left+x]=src[index[x]];
        std::memset(dst+left+span,0,(width-left-span)*sizeof(*dst));
        previous=row;
    }
}

// LEFTYP01: little-endian clip table, shared 40-pixel rows and then
// (signed x, signed y, 36 row indices) per frame. No casts to packed structs.
class PetData final {
    static constexpr unsigned limit=400*1024*1024, actions=64;
    static constexpr unsigned header=20, entry=12, rowBytes=40*4, stride=4+36*4;
    const unsigned char* bytes_{};
    HANDLE file_{INVALID_HANDLE_VALUE};
    unsigned skins_{}, rows_{}, table_{};
    unsigned palette_{},colors_{},quads_{},argb_{};

    template<class T=uint32_t> T read(size_t offset) const {
        T value;
        std::memcpy(&value,bytes_+offset,sizeof(value));
        return value;
    }
    void clear() {
        if (file_!=INVALID_HANDLE_VALUE) {
            if (bytes_) UnmapViewOfFile(bytes_);
            CloseHandle(file_);
            file_=INVALID_HANDLE_VALUE;
        }
        bytes_=nullptr;
        skins_=0;
        palette_=quads_=argb_=0;
    }
    bool validate(size_t size,unsigned skins,unsigned lineBytes=rowBytes) {
        table_=header+entry*skins*actions;
        if (size<table_ || size>limit || std::memcmp(bytes_,quads_?"LEFTYP02":"LEFTYP01",8)!=0 ||
            read(8)!=skins || read(12)!=actions) return false;
        rows_=read(16);
        if (!rows_ || rows_>(size-table_)/lineBytes) return false;
        const unsigned first=table_+rows_*lineBytes;
        for (unsigned i=header;i<table_;i+=entry) {
            const unsigned offset=read(i), count=read(i+4);
            if (offset<first || offset>size || (offset-first)%stride ||
                !count || count>(size-offset)/stride || !read(i+8)) return false;
        }
        skins_=skins;
        return true;
    }
    unsigned frameOffset(unsigned skin,unsigned action,unsigned elapsedMs) const {
        const unsigned ms=duration(skin,action);
        if (!ms) return 0;
        const unsigned clip=header+((palette_?0:skin)*actions+action)*entry;
        const unsigned count=read(clip+4);
        const unsigned index=elapsedMs>=ms ? count-1 :
            static_cast<unsigned>(uint64_t{elapsedMs}*count/ms);
        return read(clip)+stride*index;
    }
public:
    PetData()=default;
    ~PetData() { clear(); }
    PetData(const PetData&)=delete;
    PetData& operator=(const PetData&)=delete;

    bool load(const std::wstring& path) {
        clear();
        file_=CreateFileW(path.c_str(),GENERIC_READ,FILE_SHARE_READ,nullptr,OPEN_EXISTING,0,nullptr);
        LARGE_INTEGER size{};
        if (file_!=INVALID_HANDLE_VALUE && GetFileSizeEx(file_,&size) &&
            size.QuadPart>0 && size.QuadPart<=limit) {
            if (HANDLE map=CreateFileMappingW(file_,nullptr,PAGE_READONLY,0,0,nullptr)) {
                bytes_=static_cast<const unsigned char*>(MapViewOfFile(map,FILE_MAP_READ,0,0,0));
                CloseHandle(map);
                if (bytes_ && validate(static_cast<size_t>(size.QuadPart),50)) return true;
            }
        }
        clear();
        return false;
    }
    // One shared geometry track, with 50 ARGB values per pixel index.
    // The owner keeps the unpacked buffer alive and immutable until reload.
    bool loadPalette(const std::vector<unsigned char>& bytes) {
        clear();
        if (bytes.size()<4 || bytes.size()>limit) return false;
        bytes_=bytes.data();
        unsigned end=static_cast<unsigned>(bytes.size())-4;
        palette_=read(end);
        if (palette_<end && (end-palette_)%200==0 && validate(palette_,1)) {
            colors_=(end-palette_)/200;
            return true;
        }
        clear();
        return false;
    }
    // LEFTYP02 rows contain ten uint16 quad indices. A quad selects four
    // groups of 50 palette bytes; each byte indexes a fixed 256-entry table.
    bool loadCompact(const std::vector<unsigned char>& bytes) {
        clear();
        if (bytes.size()<1032 || bytes.size()>limit) return false;
        bytes_=bytes.data();
        const unsigned end=static_cast<unsigned>(bytes.size());
        argb_=end-1032;
        quads_=read(end-8);
        palette_=read(end-4);
        if (quads_ && quads_<palette_ && palette_<argb_ && (palette_-quads_)%8==0 &&
            (argb_-palette_)%50==0 && validate(quads_,1,20)) {
            // Resolve the bounds of both indirection tables once per load.
            const unsigned spans=(palette_-quads_)/8;
            colors_=(argb_-palette_)/50;
            for (unsigned i=table_;i<table_+rows_*20;i+=2)
                if (read<uint16_t>(i)>=spans) { clear(); return false; }
            for (unsigned i=quads_;i<palette_;i+=2)
                if (read<uint16_t>(i)>=colors_) { clear(); return false; }
            return true;
        }
        clear();
        return false;
    }
    unsigned duration(unsigned skin,unsigned action) const {
        if (palette_ && skin<50) skin=0;
        if (skin>=skins_ || action>=actions) return 0;
        return read(header+(skin*actions+action)*entry+8);
    }
    bool position(unsigned skin,unsigned action,unsigned elapsedMs,int& dx,int& dy) const {
        const unsigned pos=frameOffset(skin,action,elapsedMs);
        if (!pos) return false;
        dx=read<int16_t>(pos);
        dy=read<int16_t>(pos+2);
        return true;
    }
    bool frame(unsigned skin,unsigned action,unsigned elapsedMs,uint32_t* out,int& dx,int& dy) const {
        const unsigned pos=frameOffset(skin,action,elapsedMs);
        if (!pos || !out) return false;
        unsigned rows[36];
        for (unsigned y=0;y<36;++y) {
            rows[y]=read(pos+4+y*4);
            if (rows[y]>=rows_) return false;
        }
        if (quads_) {
            const auto colors=bytes_+palette_+skin;
            for (unsigned row:rows) for (unsigned x=0;x<20;x+=2) {
                const unsigned quad=quads_+8*read<uint16_t>(table_+row*20+x);
                out[0]=read(argb_+4*colors[50*read<uint16_t>(quad)]);
                out[1]=read(argb_+4*colors[50*read<uint16_t>(quad+2)]);
                out[2]=read(argb_+4*colors[50*read<uint16_t>(quad+4)]);
                out[3]=read(argb_+4*colors[50*read<uint16_t>(quad+6)]);
                out+=4;
            }
        } else {
            for (unsigned y=0;y<36;++y)
                std::memcpy(out+y*40,bytes_+table_+rows[y]*rowBytes,rowBytes);
            if (palette_) for (unsigned i=0;i<1440;++i) {
                if (out[i]>=colors_) return false;
                out[i]=read(palette_+200*out[i]+4*skin);
            }
        }
        dx=read<int16_t>(pos);
        dy=read<int16_t>(pos+2);
        return true;
    }
};
}
