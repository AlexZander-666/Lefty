#pragma once
#include "pet.h"
#include <compressapi.h>
#include <filesystem>
#include <fstream>
#include <random>
#pragma comment(lib,"cabinet.lib")

namespace lefty::ui {
inline unsigned nextPetIndex(std::minstd_rand& rng,unsigned count,unsigned previous) {
    if (previous>=count) return std::uniform_int_distribution<unsigned>(0,count-1)(rng);
    unsigned n=std::uniform_int_distribution<unsigned>(0,count-2)(rng);
    return n+(n>=previous);
}

struct PetBank {
    std::vector<unsigned char> bytes;
    PetData data;
    static std::filesystem::path path() {
        wchar_t exe[32768];
        auto len=GetModuleFileNameW(nullptr,exe,32768);
        if (!len || len>=32768) return {};
        return std::filesystem::path(exe).parent_path()/L"Lefty-pet.lzms";
    }
    bool load(const std::filesystem::path& file=path()) {
        std::ifstream in(file,std::ios::binary);
        char magic[8];
        uint32_t block[2];
        if (!in.read(magic,8) || (std::memcmp(magic,"LEFTYZ02",8) && std::memcmp(magic,"LEFTYZ03",8)) ||
            !in.read(reinterpret_cast<char*>(block),8)) return false;
        auto [size,raw]=block;
        if (!size || size>4000000 || raw<792 || raw>16000000) return false;
        std::vector<unsigned char> compressed(size);
        if (!in.read(reinterpret_cast<char*>(compressed.data()),size)) return false;
        std::vector<unsigned char> decoded(raw);
        DECOMPRESSOR_HANDLE decoder{};
        if (!CreateDecompressor(COMPRESS_ALGORITHM_LZMS,nullptr,&decoder)) return false;
        SIZE_T written{};
        BOOL ok=Decompress(decoder,compressed.data(),size,decoded.data(),raw,&written);
        CloseDecompressor(decoder);
        if (!ok || written!=raw || !(magic[7]=='3'?data.loadCompact(decoded):data.loadPalette(decoded))) return false;
        bytes.swap(decoded);
        return true;
    }
};
}
