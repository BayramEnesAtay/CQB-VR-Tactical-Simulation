"""Export the existing FloorPlanScene contract using metric, centered coordinates."""
from datetime import datetime, timezone
import math

import numpy as np
import shapely
from shapely.geometry import box

ROOM_NAMES = {1:"Outdoor",3:"Kitchen",4:"LivingRoom",5:"Bedroom",6:"Bath",
              7:"Hallway",9:"Storage",10:"Garage",11:"Other"}
FIXTURE_NAMES = {3:"Closet",4:"ElectricalAppliance",5:"Toilet",6:"Sink",
                 7:"SaunaBench",8:"Fireplace",9:"Bathtub",10:"Chimney"}


def polygon_parts(geometry):
    for part in shapely.get_parts(geometry):
        if part.geom_type=="Polygon" and part.area>1e-6:
            yield part


def wall_rectangles(geometry):
    """Partition orthogonal mask polygons into exact rectangular wall pieces."""
    result=[]
    for polygon in polygon_parts(geometry):
        xs=sorted({float(x) for ring in (polygon.exterior,*polygon.interiors) for x,_ in ring.coords})
        active={}
        for left,right in zip(xs,xs[1:]):
            if right-left<=1e-8:
                continue
            cells=list(polygon_parts(polygon.intersection(box(left,polygon.bounds[1],right,polygon.bounds[3]))))
            runs=set()
            for cell in cells:
                x0,y0,x1,y1=cell.bounds
                if abs(cell.area-(x1-x0)*(y1-y0))>1e-5:
                    raise ValueError("Non-orthogonal wall geometry cannot be exported as rectangular walls.")
                runs.add((y0,y1))
            for run in sorted(active.keys()-runs):
                start=active.pop(run)
                result.append(box(start,run[0],left,run[1]))
            for run in runs:
                active.setdefault(run,left)
        for run,start in sorted(active.items()):
            result.append(box(start,run[0],xs[-1],run[1]))
    return result


def dimensions(polygon):
    points=np.asarray(polygon.minimum_rotated_rectangle.exterior.coords)[:4]
    edges=np.roll(points,-1,axis=0)-points
    lengths=np.linalg.norm(edges,axis=1)
    axis=edges[int(np.argmax(lengths))]/max(lengths)
    if axis[0]<0 or (abs(axis[0])<1e-9 and axis[1]<0):
        axis=-axis
    center=np.asarray([polygon.centroid.x,polygon.centroid.y])
    return center,axis,float(max(lengths)),float(min(lengths))


def build_scene(geometry, image_name, image_size, content_box, meters_per_grid_pixel,
                wall_height, output_names, prediction):
    if not math.isfinite(meters_per_grid_pixel) or meters_per_grid_pixel<=0:
        raise ValueError("Invalid scene scale")
    x,y,w,h=content_box
    scale=meters_per_grid_pixel
    origin=np.array([x+w/2,y+h/2])
    if not math.isfinite(wall_height) or wall_height<=0:
        raise ValueError("Invalid wall height")
    def vec(point):
        coords=(np.asarray(point)-origin)*scale
        return {"x":float(coords[0]),"z":float(coords[1])}
    def ring(coords):
        return [vec(p) for p in list(coords)[:-1]]
    def footprint(poly):
        return ring(shapely.orient_polygons(poly).exterior.coords)
    def oriented(poly):
        center,axis,length,thickness=dimensions(poly)
        return center,axis,length,thickness,math.degrees(math.atan2(-axis[1],axis[0]))

    wall_region=shapely.union_all(geometry.wall_polygons)
    opening_cutouts=[]
    for poly in geometry.doors+geometry.windows:
        _,axis,_,_=dimensions(poly)
        x0,y0,x1,y1=poly.bounds
        # Expand only perpendicular to the opening span so cutouts punch cleanly through wall slivers.
        if abs(axis[0])>=abs(axis[1]):
            opening_cutouts.append(box(x0,y0-3.0,x1,y1+3.0))
        else:
            opening_cutouts.append(box(x0-3.0,y0,x1+3.0,y1))
    openings_geometry=shapely.union_all(opening_cutouts) if opening_cutouts else shapely.Polygon()
    cut=wall_region.difference(openings_geometry)
    walls=[]
    wall_shapes=[]
    for kind,class_id,region,height in (
        ("wall",2,cut,wall_height),
        ("railing",8,shapely.union_all(geometry.railing_polygons),1.0),
    ):
        for polygon in wall_rectangles(region):
            center,axis,length,depth,angle=oriented(polygon)
            identifier=f"wall-{len(walls)+1:04d}"
            walls.append(dict(id=identifier,kind=kind,classId=class_id,
                start=vec(center-axis*length/2),end=vec(center+axis*length/2),center=vec(center),
                length=length*scale,thickness=depth*scale,height=height,
                rotationY=angle,polygon=footprint(polygon)))
            if kind=="wall":
                wall_shapes.append((identifier,polygon,axis))

    warnings=["Scale is a user-adjustable estimate unless calibrated to a known dimension.",
              "Opening heights are display defaults. Unity wall pieces leave full-height gaps; lintels and sills are reconstructed by the receiving scene."]
    openings=[]
    for kind,class_id,polygons,bottom,height in (
        ("door",2,geometry.doors,0.,wall_height*.82),
        ("window",1,geometry.windows,wall_height*.32,wall_height*.50),
    ):
        for polygon in polygons:
            center,axis,width,depth,angle=oriented(polygon)
            # Associate an adjacent parallel wall segment only when spatially supported.
            near=[(other.distance(polygon),identifier) for identifier,other,wall_axis in wall_shapes
                  if abs(float(axis@wall_axis))>.9 and other.distance(polygon)<=max(3.,depth)]
            host=min(near)[1] if near else ""
            identifier=f"opening-{len(openings)+1:04d}"
            if not host:
                warnings.append(f"{identifier}: no confidently associated wall segment.")
            openings.append(dict(id=identifier,kind=kind,classId=class_id,hostWallId=host,
                center=vec(center),width=width*scale,depth=depth*scale,rotationY=angle,
                bottom=bottom,height=height,polygon=footprint(polygon)))

    rooms=[]
    for polygon,kind in zip(geometry.room_polygons,geometry.room_types,strict=True):
        class_id=kind["class"]
        name=ROOM_NAMES[class_id]
        rooms.append(dict(id=f"room-{len(rooms)+1:04d}",classId=class_id,className=name,
            displayName=name,area=float(polygon.area*scale**2),perimeter=float(polygon.length*scale),
            center=vec((polygon.centroid.x,polygon.centroid.y)),polygon=footprint(polygon),
            holes=[{"points":ring(h.coords)} for h in polygon.interiors]))
    fixtures=[]
    for class_id,polygon in geometry.fixture_polygons:
        center,_,width,depth,angle=oriented(polygon)
        name=FIXTURE_NAMES[class_id]
        fixtures.append(dict(id=f"fixture-{len(fixtures)+1:04d}",classId=class_id,className=name,
            displayName=name,center=vec(center),width=width*scale,depth=depth*scale,
            rotationY=angle,polygon=footprint(polygon)))
    return dict(schemaVersion="1.0",generator=dict(app="Floor Plan 3D Studio",appVersion="0.1.0",
        pipeline="MiT-U-Net-B2 Hybrid + Guarded",checkpointEpoch=14,threshold=.25,
        baseCheckpointSha256=prediction.get("base_checkpoint_sha256",""),
        endpointCheckpointSha256=prediction.get("checkpoint_sha256",""),
        createdAt=datetime.now(timezone.utc).isoformat()),
        source=dict(imageName=image_name,widthPx=image_size[0],heightPx=image_size[1]),
        units=dict(length="meters",metersPerPixel=scale*512/max(image_size),upAxis="Y",
                   handedness="left",planeMapping="image +x to Unity +X, image +y to Unity +Z, centered",
                   polygonWinding="counterclockwise in XZ coordinates"),
        settings=dict(wallHeight=wall_height,planScale=scale/.02,doorHeight=wall_height*.82,
            windowSillHeight=wall_height*.32,windowHeight=wall_height*.50,railingHeight=1.,floorMaterial=""),
        bounds=dict(min=vec((x,y)),max=vec((x+w,y+h)),size={"x":w*scale,"z":h*scale}),
        stats=dict(wallCount=sum(r["kind"]=="wall" for r in walls),railingCount=sum(r["kind"]=="railing" for r in walls),
            doorCount=sum(r["kind"]=="door" for r in openings),windowCount=sum(r["kind"]=="window" for r in openings),
            roomCount=len(rooms),fixtureCount=len(fixtures),totalFloorArea=sum(r["area"] for r in rooms if r["classId"]!=1)),
        walls=walls,openings=openings,rooms=rooms,fixtures=fixtures,files=output_names,warnings=warnings)
