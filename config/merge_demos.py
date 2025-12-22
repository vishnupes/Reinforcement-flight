#!/usr/bin/env python3
"""
Script to merge multiple ML-Agents demo files into a single demo file.
Compatible with ML-Agents 1.1.0
"""

import sys
from mlagents_envs.communicator_objects.agent_info_action_pair_pb2 import (
    AgentInfoActionPairProto,
)
from mlagents_envs.communicator_objects.brain_parameters_pb2 import BrainParametersProto
from mlagents_envs.communicator_objects.demonstration_meta_pb2 import (
    DemonstrationMetaProto,
)
from google.protobuf.internal.decoder import _DecodeVarint32
from google.protobuf.internal.encoder import _EncodeVarint

def load_demo_file(file_path):
    """Load a demo file and return its protobuf components."""
    with open(file_path, "rb") as fp:
        data = fp.read()
    
    next_pos, pos, obs_decoded = 0, 0, 0
    brain_param_proto = None
    meta_data_proto = None
    trajectories = []
    
    while pos < len(data):
        next_pos, pos = _DecodeVarint32(data, pos)
        
        if obs_decoded == 0:
            # First message is meta data
            meta_data_proto = DemonstrationMetaProto()
            meta_data_proto.ParseFromString(data[pos : pos + next_pos])
            obs_decoded += 1
            pos += next_pos
            continue
        
        if obs_decoded == 1:
            # Second message is brain parameters
            brain_param_proto = BrainParametersProto()
            brain_param_proto.ParseFromString(data[pos : pos + next_pos])
            obs_decoded += 1
            pos += next_pos
            continue
        
        # Remaining messages are trajectories
        agent_info_action = AgentInfoActionPairProto()
        agent_info_action.ParseFromString(data[pos : pos + next_pos])
        trajectories.append(agent_info_action)
        pos += next_pos
    
    return brain_param_proto, trajectories, meta_data_proto

def write_merged_demo(output_path, brain_param_proto, all_trajectories, meta_proto):
    """Write merged demo file."""
    with open(output_path, "wb") as fp:
        # Write meta data
        _write_proto(fp, meta_proto)
        
        # Write brain parameters
        _write_proto(fp, brain_param_proto)
        
        # Write all trajectories
        for traj in all_trajectories:
            _write_proto(fp, traj)

def _write_proto(fp, proto):
    """Write a protobuf message with length prefix."""
    s = proto.SerializeToString()
    _EncodeVarint(fp.write, len(s))
    fp.write(s)

def merge_demo_files(input_files, output_file):
    """
    Merge multiple demo files into one.
    
    Args:
        input_files: List of paths to input demo files
        output_file: Path to output merged demo file
    """
    print(f"Merging {len(input_files)} demo files...")
    
    brain_param_proto = None
    all_trajectories = []
    meta_proto = None
    
    for i, demo_file in enumerate(input_files):
        print(f"Loading demo {i+1}/{len(input_files)}: {demo_file}")
        try:
            brain_params, trajectories, meta = load_demo_file(demo_file)
            
            # Use the first file's parameters as reference
            if brain_param_proto is None:
                brain_param_proto = brain_params
                meta_proto = meta
            
            # Append all trajectories from this demo
            all_trajectories.extend(trajectories)
            
            print(f"  - Loaded {len(trajectories)} trajectory steps")
            
        except Exception as e:
            print(f"  - Error loading {demo_file}: {e}")
            import traceback
            traceback.print_exc()
            continue
    
    if not all_trajectories:
        print("Error: No valid demonstrations were loaded!")
        return False
    
    # Update meta with total number of steps
    if meta_proto:
        meta_proto.number_steps = len(all_trajectories)
    
    # Write merged demo file
    print(f"\nWriting merged demo to: {output_file}")
    print(f"Total trajectory steps: {len(all_trajectories)}")
    
    try:
        write_merged_demo(output_file, brain_param_proto, all_trajectories, meta_proto)
        print("✓ Successfully merged demo files!")
        return True
    except Exception as e:
        print(f"Error writing merged demo: {e}")
        import traceback
        traceback.print_exc()
        return False

if __name__ == "__main__":
    # Demo files to merge
    input_files = [
        "/home/vishnu/rlflight/Reinforcement-flight/demo/pitchcontrol_8.demo",
        "/home/vishnu/rlflight/Reinforcement-flight/demo/pitchcontrol_19.demo",
        "/home/vishnu/rlflight/Reinforcement-flight/demo/pitchcontrol_20.demo",
        "/home/vishnu/rlflight/Reinforcement-flight/demo/pitchcontrol_21.demo",
        "/home/vishnu/rlflight/Reinforcement-flight/demo/pitchcontrol_22.demo",
    ]
    
    output_file = "/home/vishnu/rlflight/Reinforcement-flight/demo/pitchcontrol_merged.demo"
    
    success = merge_demo_files(input_files, output_file)
    sys.exit(0 if success else 1)