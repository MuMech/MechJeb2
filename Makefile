# Makefile for building MechJeb

ifeq ($(OS),Windows_NT)
	# do 'Doze stuff
else
	UNAME_S := $(shell uname -s)
	ifeq ($(UNAME_S),Linux)
		ifndef XDG_DATA_HOME
			XDG_DATA_HOME := ${HOME}/.local/share
		endif
		ifndef KSPDIR
			KSPDIR := ${XDG_DATA_HOME}/Steam/SteamApps/common/Kerbal Space Program
		endif
		MANAGED := ${KSPDIR}/KSP_Data/Managed/
	endif
	ifeq ($(UNAME_S),Darwin)
		ifndef KSPDIR
			KSPDIR  := ${HOME}/Library/Application Support/Steam/steamapps/common/Kerbal Space Program
		endif
		ifndef MANAGED
		MANAGED := ${KSPDIR}/KSP.app/Contents/Resources/Data/Managed/
		endif
	endif
endif


# the sources of each project, without the files dotnet build generates in obj/ (and bin/), which would be compiled twice
SOURCES = $(shell find $(1) -name "*.cs" -not -path "*/obj/*" -not -path "*/bin/*")
MECHJEBFILES := $(call SOURCES,MechJeb2)
MECHJABLIBFILES := $(call SOURCES,MechJebLib)
MECHJABLIBIBINDINGSFILES := $(call SOURCES,MechJebLibBindings)
ALGLIBFILES := $(call SOURCES,alglib)
MECHJEBUIFILES := $(call SOURCES,MechJeb2.UI/src MechJeb2.UI/KodeKit MechJeb2.UI/KodeUI)
MECHJEBWEBUIFILES := $(shell find MechJeb2.WebUI/src MechJeb2.WebUI/web -type f)

# nuget restore puts the projects' PackageReferences in the global packages folder, not in a packages/ folder here
NUGET_PACKAGES ?= ${HOME}/.nuget/packages
JETBRAINS_ANNOTATIONS := ${NUGET_PACKAGES}/jetbrains.annotations/2023.3.0/lib/net20/JetBrains.Annotations.dll

RESGEN2 := resgen2
CSC     := csc
GIT     := git
TAR     := tar
ZIP     := zip

VERSION := $(shell ${GIT} describe --tags --always)

all: build

info:
	@echo "== MechJeb2 Build Information =="
	@echo "  resgen2: ${RESGEN2}"
	@echo "  csc:     ${CSC}"
	@echo "  git:     ${GIT}"
	@echo "  tar:     ${TAR}"
	@echo "  zip:     ${ZIP}"
	@echo "  KSP Data: ${KSPDIR}"
	@echo "================================"

build: build/MechJeb2.dll build/MechJebLib.dll build/MechJebLibBindings.dll build/alglib.dll build/MechJeb2.UI.dll build/MechJeb2.WebUI.dll

# Build alglib first (no dependencies beyond system)
build/alglib.dll: ${ALGLIBFILES}
	mkdir -p build
	${CSC} /noconfig /target:library /checked- /nowarn:1701,1702,2008 /langversion:9.0 /nostdlib+ /platform:AnyCPU /warn:4 /errorendlocation /highentropyva- /optimize+ /debug- /filealign:512 \
		/reference:"${MANAGED}/mscorlib.dll" \
		/reference:"${MANAGED}/System.Core.dll" \
		/reference:"${MANAGED}/System.dll" \
		/reference:"${MANAGED}/System.Xml.dll" \
		${ALGLIBFILES} \
		-out:$@

# Build MechJebLib (depends on alglib and JetBrains.Annotations)
build/MechJebLib.dll: ${MECHJABLIBFILES} build/alglib.dll
	mkdir -p build
	${CSC} /noconfig /target:library /checked- /nowarn:1701,1702,2008 /langversion:9.0 /nostdlib+ /platform:AnyCPU /warn:4 /errorendlocation /highentropyva- /optimize+ /debug- /filealign:512 \
		/reference:"${MANAGED}/mscorlib.dll" \
		/reference:"${MANAGED}/System.Core.dll" \
		/reference:"${MANAGED}/System.dll" \
		/reference:"build/alglib.dll" \
		/reference:"${JETBRAINS_ANNOTATIONS}" \
		${MECHJABLIBFILES} \
		-out:$@

# Build MechJebLibBindings (depends on MechJebLib and KSP assemblies)  
build/MechJebLibBindings.dll: ${MECHJABLIBIBINDINGSFILES} build/MechJebLib.dll
	mkdir -p build
	${CSC} /noconfig /target:library /checked- /nowarn:1701,1702,2008 /langversion:9.0 /nostdlib+ /platform:AnyCPU /warn:4 /errorendlocation /highentropyva- /optimize+ /debug- /filealign:512 \
		/reference:"${MANAGED}/Assembly-CSharp.dll" \
		/reference:"${MANAGED}/Assembly-CSharp-firstpass.dll" \
		/reference:"${MANAGED}/mscorlib.dll" \
		/reference:"${MANAGED}/System.Core.dll" \
		/reference:"${MANAGED}/System.dll" \
		/reference:"${MANAGED}/UnityEngine.CoreModule.dll" \
		/reference:"${MANAGED}/UnityEngine.IMGUIModule.dll" \
		/reference:"build/MechJebLib.dll" \
		${MECHJABLIBIBINDINGSFILES} \
		-out:$@

# Build main MechJeb2 assembly (depends on everything)
build/MechJeb2.dll: ${MECHJEBFILES} build/MechJebLib.dll build/MechJebLibBindings.dll build/alglib.dll
	mkdir -p build
	${RESGEN2} -usesourcepath MechJeb2/Properties/Resources.resx build/Resources.resources
	${CSC} /noconfig /target:library /checked- /nowarn:1701,1702,2008 /langversion:9.0 /nostdlib+ /platform:AnyCPU /warn:4 /errorendlocation /highentropyva- /optimize+ /debug- /filealign:512 \
		/reference:"${MANAGED}/Assembly-CSharp.dll" \
		/reference:"${MANAGED}/Assembly-CSharp-firstpass.dll" \
		/reference:"${MANAGED}/mscorlib.dll" \
		/reference:"${MANAGED}/System.Core.dll" \
		/reference:"${MANAGED}/System.dll" \
		/reference:"${MANAGED}/UnityEngine.AnimationModule.dll" \
		/reference:"${MANAGED}/UnityEngine.AssetBundleModule.dll" \
		/reference:"${MANAGED}/UnityEngine.CoreModule.dll" \
		/reference:"${MANAGED}/UnityEngine.IMGUIModule.dll" \
		/reference:"${MANAGED}/UnityEngine.InputLegacyModule.dll" \
		/reference:"${MANAGED}/UnityEngine.PhysicsModule.dll" \
		/reference:"${MANAGED}/UnityEngine.TextRenderingModule.dll" \
		/reference:"${MANAGED}/UnityEngine.UI.dll" \
		/reference:"${MANAGED}/UnityEngine.VehiclesModule.dll" \
		/reference:"build/MechJebLib.dll" \
		/reference:"build/MechJebLibBindings.dll" \
		/reference:"build/alglib.dll" \
		/reference:JetBrainsAnnotations="${JETBRAINS_ANNOTATIONS}" \
		${MECHJEBFILES} \
		-out:$@ \
		-resource:build/Resources.resources,MuMech.Properties.Resources.resources

# Build the UI, MechJeb's windows (KodeUI and KodeKit compiled in). Required: MechJeb has no other windows
build/MechJeb2.UI.dll: ${MECHJEBUIFILES} build/MechJeb2.dll build/MechJebLibBindings.dll build/MechJebLib.dll build/alglib.dll
	mkdir -p build
	${CSC} /noconfig /target:library /checked- /nowarn:1701,1702,2008,0414,0649,0168,0219 /langversion:8.0 /nostdlib+ /platform:AnyCPU /warn:4 /errorendlocation /highentropyva- /optimize+ /debug- /filealign:512 \
		/reference:"${MANAGED}/Assembly-CSharp.dll" \
		/reference:"${MANAGED}/Assembly-CSharp-firstpass.dll" \
		/reference:"${MANAGED}/mscorlib.dll" \
		/reference:"${MANAGED}/System.Core.dll" \
		/reference:"${MANAGED}/System.dll" \
		/reference:"${MANAGED}/UnityEngine.dll" \
		/reference:"${MANAGED}/UnityEngine.CoreModule.dll" \
		/reference:"${MANAGED}/UnityEngine.UI.dll" \
		/reference:"${MANAGED}/UnityEngine.UIModule.dll" \
		/reference:"${MANAGED}/UnityEngine.IMGUIModule.dll" \
		/reference:"${MANAGED}/UnityEngine.TextRenderingModule.dll" \
		/reference:"${MANAGED}/UnityEngine.InputLegacyModule.dll" \
		/reference:"${MANAGED}/UnityEngine.ImageConversionModule.dll" \
		/reference:"${MANAGED}/UnityEngine.Physics2DModule.dll" \
		/reference:"build/MechJeb2.dll" \
		/reference:"build/MechJebLibBindings.dll" \
		/reference:"build/MechJebLib.dll" \
		/reference:"build/alglib.dll" \
		${MECHJEBUIFILES} \
		-out:$@

# Build the web page's DLL (optional: MechJeb runs without it), the page's files compiled in as resources named web/<path>
build/MechJeb2.WebUI.dll: ${MECHJEBWEBUIFILES} build/MechJeb2.UI.dll
	mkdir -p build
	${CSC} /noconfig /target:library /checked- /nowarn:1701,1702,2008 /langversion:8.0 /nostdlib+ /platform:AnyCPU /warn:4 /errorendlocation /highentropyva- /optimize+ /debug- /filealign:512 \
		/reference:"${MANAGED}/Assembly-CSharp.dll" \
		/reference:"${MANAGED}/mscorlib.dll" \
		/reference:"${MANAGED}/System.Core.dll" \
		/reference:"${MANAGED}/System.dll" \
		/reference:"${MANAGED}/UnityEngine.dll" \
		/reference:"${MANAGED}/UnityEngine.CoreModule.dll" \
		/reference:"${MANAGED}/Assembly-CSharp-firstpass.dll" \
		/reference:"${MANAGED}/UnityEngine.UI.dll" \
		/reference:"build/MechJeb2.dll" \
		/reference:"build/MechJeb2.UI.dll" \
		/recurse:"MechJeb2.WebUI/src/*.cs" \
		$(foreach f,$(shell find MechJeb2.WebUI/web -type f),-resource:$(f),$(patsubst MechJeb2.WebUI/%,%,$(f))) \
		-out:$@

package: build ${MECHJEBFILES}
	mkdir -p package/MechJeb2/Plugins
	cp -r Parts package/MechJeb2/
	cp -r Icons package/MechJeb2/
	cp -r Bundles package/MechJeb2/
	cp -r Localization package/MechJeb2/
	cp LandingSites.cfg package/MechJeb2/
	cp build/MechJeb2.dll build/MechJebLib.dll build/MechJebLibBindings.dll build/alglib.dll build/MechJeb2.UI.dll build/MechJeb2.WebUI.dll package/MechJeb2/Plugins/
	cp LICENSE.md README.md package/MechJeb2/
	cp MechJeb2.UI/KodeUI/LICENSE.md package/MechJeb2/LICENSE-KodeUI.md
	cp MechJeb2.UI/KodeKit/LICENSE.md package/MechJeb2/LICENSE-KodeKit.md
	cp MechJeb2.WebUI/uisdk-LICENSE.md package/MechJeb2/LICENSE-ui-sdk.md

%.tar.gz:
	${TAR} zcf $@ package/MechJeb2

tar.gz: package MechJeb-${VERSION}.tar.gz

%.zip:
	${ZIP} -9 -r $@ package/MechJeb2

zip: package MechJeb-${VERSION}.zip


clean:
	@echo "Cleaning up build and package directories..."
	rm -rf build/ package/

install: build
	mkdir -p "${KSPDIR}"/GameData/MechJeb2/Plugins
	cp -r Parts "${KSPDIR}"/GameData/MechJeb2/
	cp -r Icons "${KSPDIR}"/GameData/MechJeb2/
	cp -r Bundles "${KSPDIR}"/GameData/MechJeb2/
	cp -r Localization "${KSPDIR}"/GameData/MechJeb2/
	cp LandingSites.cfg "${KSPDIR}"/GameData/MechJeb2/
	cp build/MechJeb2.dll build/MechJebLib.dll build/MechJebLibBindings.dll build/alglib.dll build/MechJeb2.UI.dll build/MechJeb2.WebUI.dll "${KSPDIR}"/GameData/MechJeb2/Plugins/

uninstall: info
	rm -rf "${KSPDIR}"/GameData/MechJeb2/Plugins
	rm -rf "${KSPDIR}"/GameData/MechJeb2/Parts
	rm -rf "${KSPDIR}"/GameData/MechJeb2/Icons


.PHONY : all info build package tar.gz zip clean install uninstall
