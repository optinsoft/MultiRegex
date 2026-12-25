## 1\. windows (msys2 ucrt64)
```
pacman -S --needed mingw-w64-ucrt-x86_64-{gcc,cmake,ninja,boost,ragel,pkgconf,python}

git clone --recurse-submodules https://github.com/optinsoft/MultiRegex

cmake -S vectorscan -B build -G Ninja -DCMAKE_BUILD_TYPE=Release -DBUILD_SHARED_LIBS=ON -DCMAKE_SHARED_LINKER_FLAGS="-static"
cmake --build build --target hs_shared
```
## 2\. linux (wsl)
```
sudo apt update  
sudo apt install -y build-essential cmake ninja-build ragel pkg-config python3 git

git clone --recurse-submodules https://github.com/optinsoft/MultiRegex

cmake -S vectorscan -B build -G Ninja -DCMAKE_BUILD_TYPE=Release -DBUILD_SHARED_LIBS=ON  
cmake --build build --target hs_shared

mkdir -p ./native/linux-x64/  
cp -L build/lib/libhs.so.5 ./native/linux-x64/
```
## 3\. macos
```
brew install boost ragel cmake ninja pkg-config

git clone --recurse-submodules https://github.com/optinsoft/MultiRegex

cmake -S vectorscan -B build -G Ninja -DCMAKE_BUILD_TYPE=Release -DBUILD_SHARED_LIBS=ON -DCMAKE_OSX_DEPLOYMENT_TARGET=12.0  
cmake --build build --target hs_shared

mkdir -p native/osx-arm64  
cp -L build/lib/libhs.5.dylib native/osx-arm64/
```
## 4. linux on macos (devcontainer)
```
cmake -S vectorscan -B build -G Ninja -DCMAKE_BUILD_TYPE=Release -DBUILD_SHARED_LIBS=ON  
cmake --build build --target hs_shared -j 2

mkdir -p native/linux-arm64  
cp -L build/lib/libhs.so.5 native/linux-arm64/
```