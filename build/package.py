#!/usr/bin/env python3
"""Builds the Sitecore install package (a zip with package.zip inside) from the compiled module and the serialized items.

Sitecore's own package designer needs a running Sitecore. This writes the same format, so a release can be built anywhere.
Usage: package.py <directory with the DLLs> <version> <output.zip>
"""
import io
import pathlib
import sys
import uuid
import zipfile
from xml.sax.saxutils import escape, quoteattr

import yaml

ROOT = pathlib.Path(__file__).resolve().parent.parent
MODULE = ROOT / "src" / "BlueBillywig.Sitecore"
DLLS = ["BlueBillywig.Sitecore.dll", "BlueBillywig.Sitecore.Core.dll"]
NAME = "Blue Billywig for Sitecore (alpha)"
SORT_FIELD = "ba3f86a2-4a1c-4d78-b63d-91c2779c1b5e"
CREATED_FIELD = "25bed78c-4957-4165-998a-ca1b52f67497"
REVISION_FIELD = "8cdc337e-a112-42fb-bbb4-4143751e123f"
# Fixed, so the same source gives the same package.
STAMP = (2026, 1, 1, 0, 0, 0)
TEMPLATE_NAMES = {
    "a87a00b1-e6db-45ab-8b54-636fec3b5523": "folder",
    "0437fee2-44c9-46a6-abe9-28858d9fee8c": "template folder",
    "f8a17d6a-118e-4cd7-b5f5-88ff37a4f237": "template field type",
    "998b965e-6ab8-4568-810f-8101d60d0cc3": "menu item",
    "02404208-46d4-49bf-988b-eb363a52a1c9": "webedit button",
    "ab86861a-6030-46c5-b394-e8f99e8b87db": "template",
    "e269fbb5-3750-427a-9149-7aa950b49301": "template section",
    "455a3e98-a627-4b40-8035-e683a0331ac7": "template field",
    "7ee0975b-0698-493e-b3a2-0b2ef33d0522": "rendering folder",
    "99f8905d-4a87-4eb8-9f8b-a9bebfb3add6": "view rendering",
}


def braces(value):
    return "{" + str(value).upper() + "}"


def read_items():
    items = []
    for database in ("core", "master"):
        for path in sorted((ROOT / "items" / database).rglob("*.yml")):
            item = yaml.load(path.read_text("utf-8"), Loader=yaml.BaseLoader)
            item["Database"] = database
            items.append(item)
    known = {i["ID"]: i["Path"].rsplit("/", 1)[1].lower() for i in items}
    for item in items:
        item["TemplateName"] = TEMPLATE_NAMES.get(item["Template"]) or known[item["Template"]]
    # Parents before children, core before master: the field type exists before the template that uses it.
    return sorted(items, key=lambda i: (i["Database"], i["Path"].count("/"), i["Path"]))


def item_entries(item):
    name = item["Path"].rsplit("/", 1)[1]
    folder = f"{item['Database']}{item['Path']}/{braces(item['ID'])}"
    for language in item["Languages"]:
        for version in language["Versions"]:
            groups = [("Shared", item.get("SharedFields", [])), ("Unversioned", language.get("Fields", [])), ("Versioned", list(version.get("Fields", [])))]
            values = {f["ID"]: f["Value"].rstrip("\n") for _, fields in groups for f in fields}
            content = "|".join(f"{k}={v}" for k, v in sorted(values.items()))
            revision = str(uuid.uuid5(uuid.UUID(item["ID"]), content))
            groups[2][1].append({"ID": REVISION_FIELD, "Hint": "__Revision", "Value": revision})
            fields = "".join(
                f"<field tfid={quoteattr(braces(f['ID']))} key={quoteattr(f['Hint'].lower())} type=\"Single-Line Text\"><content>{escape(f['Value'].rstrip(chr(10)))}</content></field>"
                for _, group in groups for f in group)
            xml = (
                f"<item name={quoteattr(name)} key={quoteattr(name.lower())} id=\"{braces(item['ID'])}\" tid=\"{braces(item['Template'])}\""
                f" mid=\"{braces(uuid.UUID(int=0))}\" sortorder=\"{values.get(SORT_FIELD, '100')}\" language=\"{language['Language']}\" version=\"{version['Version']}\""
                f" template={quoteattr(item['TemplateName'])} parentid=\"{braces(item['Parent'])}\" created=\"{values[CREATED_FIELD]}\"><fields>{fields}</fields></item>")
            sharing = "|".join(f"{braces(f['ID'])}:{kind}" for kind, group in groups for f in group)
            # Merge/Clear: an update replaces our own fields and leaves items that others added below ours alone.
            properties = [
                f"database={item['Database']}", f"id={braces(item['ID'])}", f"language={language['Language']}", f"version={version['Version']}",
                f"revision={revision}", f"fieldproperties={sharing}", "id_InstallMode=Merge", "id_VersionMergeMode=Clear"]
            path = f"items/{folder}/{language['Language']}/{version['Version']}/xml"
            yield path, xml.encode("utf-8"), "\r\n".join(properties) + "\r\n"


def read_files(dll_directory):
    for dll in DLLS:
        yield "bin/" + dll, (dll_directory / dll).read_bytes()
    for folder in ("App_Config", "Views", "sitecore modules"):
        for path in sorted((MODULE / folder).rglob("*")):
            if path.is_file() and not path.name.endswith(".Local.config"):
                yield path.relative_to(MODULE).as_posix(), path.read_bytes()


def project_xml(version, items, files):
    def entries(values):
        return "".join(f"<x-item>{escape(v)}</x-item>" for v in values)

    item_paths = [f"/{i['Database']}{i['Path']}/{braces(i['ID'])}/invariant/0" for i in items]
    return (
        f"<project><Metadata><metadata><PackageName>{NAME}</PackageName><Author>Blue Billywig</Author><Version>{version}</Version><Revision />"
        "<License>MIT</License><Comment /><Attributes /><Readme>Alpha version, without any guarantee. Do not install it on a production site.</Readme><Publisher>Blue Billywig</Publisher><PostStep /><PackageID /></metadata></Metadata>"
        "<SaveProject>True</SaveProject><Sources>"
        f"<xitems><Entries>{entries(item_paths)}</Entries><SkipVersions>False</SkipVersions>"
        "<Converter><ItemToEntryConverter><Transforms /></ItemToEntryConverter></Converter><Include /><Exclude /><Name>Items</Name></xitems>"
        f"<xfiles><Entries>{entries('/' + f for f in files)}</Entries>"
        "<Converter><FileToEntryConverter><Root>/</Root><Transforms /></FileToEntryConverter></Converter><Include /><Exclude /><Name>Files</Name></xfiles>"
        "</Sources><Converter><TrivialConverter><Transforms /></TrivialConverter></Converter><Include /><Exclude /><Name /></project>")


def add(archive, name, data):
    info = zipfile.ZipInfo(name, STAMP)
    info.compress_type = zipfile.ZIP_DEFLATED
    archive.writestr(info, data)


def main():
    dll_directory, version, output = pathlib.Path(sys.argv[1]), sys.argv[2], pathlib.Path(sys.argv[3])
    items, files = read_items(), dict(read_files(dll_directory))
    inner = io.BytesIO()
    with zipfile.ZipFile(inner, "w") as archive:
        # The version of the package format's host, not of the module; the installer only wants it to be there.
        add(archive, "installer/version", "14.00.000000.000000")
        add(archive, "installer/project", project_xml(version, items, files))
        for name, value in {
            "name": NAME, "author": "Blue Billywig", "publisher": "Blue Billywig", "version": version, "license": "MIT", "revision": "",
            "comment": "", "packageid": "", "poststep": "",
            "readme": "ALPHA VERSION, WITHOUT ANY GUARANTEE. Never tried in a real Sitecore. Do not install it on a production site.\n\nNext: set your publication and API key in App_Config/Include/BlueBillywig (see BlueBillywig.Local.config.example), then publish"
                      " /sitecore/templates/Blue Billywig and /sitecore/layout/Renderings/Blue Billywig.",
        }.items():
            add(archive, f"metadata/sc_{name}.txt", value)
        for item in items:
            for path, xml, properties in item_entries(item):
                add(archive, path, xml)
                add(archive, "properties/" + path, b"\xef\xbb\xbf" + properties.encode("utf-8"))
        for path, data in files.items():
            add(archive, "files/" + path, data)
            add(archive, "properties/files/" + path, b"\xef\xbb\xbftype=file\r\n")
    output.parent.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(output, "w") as archive:
        add(archive, "package.zip", inner.getvalue())
    print(f"{output}: {len(items)} items, {len(files)} files")


if __name__ == "__main__":
    main()
